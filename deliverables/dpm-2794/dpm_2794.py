#!/usr/bin/env python3
"""Download and audit sequential Palace Museum resource 2794 PDFs."""
import argparse
import csv
import fcntl
import hashlib
import json
from pathlib import Path
import re
import tempfile
import time
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen
from urllib.robotparser import RobotFileParser
from zipfile import ZIP_STORED, ZipFile

import fitz

SITE = "https://www.dpm.org.cn"
BASE = f"{SITE}/Uploads/pdf/2794"
USER_AGENT = "DPM2794ResearchDownloader/1.0"
KNOWN = (1, 2, 3, 4, 5, 190, 191, 196)
BLOCK_CODES = {401, 403, 407, 429, 451, 503}
FIELDS = ("page", "filename", "url", "status", "http", "bytes", "sha256",
          "preview_sha256", "ink_fraction", "ocr_characters", "printed_footer_ocr",
          "review", "error")


class PreflightError(Exception):
    """A request to the PDF was skipped because its preflight failed."""


def filename(page):
    return f"T{page:05d}_00.pdf"


def url(page, site=SITE):
    return f"{site}/Uploads/pdf/2794/{filename(page)}"


def inspect_pdf(data):
    if not data.startswith(b"%PDF-") or not data.rstrip().endswith(b"%%EOF"):
        raise ValueError("Missing PDF header or end marker")
    with fitz.open(stream=data, filetype="pdf") as document:
        if document.is_repaired or document.needs_pass or len(document) != 1:
            raise ValueError("Expected one PDF page requiring no password or repair")
        page = document[0]
        preview = page.get_pixmap(matrix=fitz.Matrix(0.5, 0.5), colorspace=fitz.csGRAY)
        body = fitz.Rect(0, 0, page.rect.width, page.rect.height * 0.85)
        body_preview = page.get_pixmap(matrix=fitz.Matrix(0.5, 0.5), colorspace=fitz.csGRAY, clip=body)
        text = page.get_text()
        footer = fitz.Rect(0, page.rect.height * 0.88, page.rect.width, page.rect.height)
        footer_lines = page.get_text(clip=footer).strip().splitlines()
        footer_ocr = footer_lines[-1].strip() if footer_lines else ""
    return {
        "bytes": len(data),
        "sha256": hashlib.sha256(data).hexdigest(),
        "preview_sha256": hashlib.sha256(
            f"{preview.width}x{preview.height}:".encode() + preview.samples
        ).hexdigest(),
        "ink_fraction": round(
            sum(level < 230 for level in body_preview.samples) / (body_preview.width * body_preview.height), 6
        ),
        "ocr_characters": len(text.strip()),
        "printed_footer_ocr": footer_ocr,
    }


def request(address):
    return urlopen(Request(address, headers={"User-Agent": USER_AGENT}), timeout=30)


def check_robots(pages, site):
    rules = RobotFileParser()
    try:
        with request(f"{site}/robots.txt") as response:
            rules.parse(response.read().decode("utf-8-sig", errors="replace").splitlines())
    except HTTPError as error:
        if error.code not in {404, 410}:
            raise
        rules.parse([])
    forbidden = next((page for page in pages if not rules.can_fetch(USER_AGENT, url(page, site))), None)
    if forbidden is not None:
        raise ValueError(f"robots.txt disallows {url(forbidden, site)}")
    return max(rules.crawl_delay(USER_AGENT) or 0, rules.crawl_delay("*") or 0)


def save_original(path, data):
    with tempfile.NamedTemporaryFile(dir=path.parent, prefix=".incoming-", delete=False) as stream:
        temporary = Path(stream.name)
        try:
            stream.write(data)
            stream.close()
            temporary.replace(path)
        finally:
            temporary.unlink(missing_ok=True)


def audit(root, pages, delay, download, site=SITE):
    originals = root / "originals"
    originals.mkdir(parents=True, exist_ok=True)
    rows = []
    seen_files = {}
    seen_previews = {}
    stopped = ""
    robots_checked = False
    request_started = 0.0
    with (root / "verification.csv").open("w", newline="", encoding="utf-8-sig") as report, (
        root / "failed_pages.csv"
    ).open("w", newline="", encoding="utf-8-sig") as failures:
        writer = csv.DictWriter(report, FIELDS)
        failure_writer = csv.DictWriter(failures, FIELDS)
        writer.writeheader()
        failure_writer.writeheader()
        for page in pages:
            name = filename(page)
            path = originals / name
            row = {"page": page, "filename": name, "url": url(page, site)}
            try:
                if path.exists():
                    row.update(inspect_pdf(path.read_bytes()), status="cached")
                elif not download or stopped:
                    row.update(status="not_attempted", error=stopped or "Not found in originals directory")
                else:
                    row["status"] = "failed"
                    if not robots_checked:
                        request_started = time.monotonic()
                        try:
                            delay = max(delay, check_robots(pages, site))
                        except (OSError, ValueError) as error:
                            stopped = f"robots.txt check blocked: {error}"
                            raise PreflightError(stopped) from error
                        robots_checked = True
                    time.sleep(max(0, request_started + delay - time.monotonic()))
                    request_started = time.monotonic()
                    with request(row["url"]) as response:
                        row["http"] = response.status
                        if response.status != 200:
                            raise ValueError(f"Expected HTTP 200, got {response.status}")
                        data = response.read()
                    row.update(inspect_pdf(data))
                    save_original(path, data)
                    row["status"] = "downloaded"
            except PreflightError as error:
                row.update(status="not_attempted", error=str(error))
            except HTTPError as error:
                row.update(status="failed", http=error.code, error=str(error))
                if error.code in BLOCK_CODES:
                    retry_after = error.headers.get("Retry-After")
                    stopped = f"Stopped after HTTP {error.code}"
                    if retry_after:
                        stopped += f"; Retry-After: {retry_after}"
            except (OSError, ValueError, RuntimeError) as error:
                row.update(status="failed", error=str(error))
                if isinstance(error, URLError) and "403" in str(error.reason):
                    stopped = "Stopped after proxy tunnel returned HTTP 403"

            if row["status"] in {"cached", "downloaded"}:
                findings = []
                previous = seen_files.setdefault(row["sha256"], page)
                if previous != page:
                    findings.append(f"identical file: {filename(previous)}")
                previous = seen_previews.setdefault(row["preview_sha256"], page)
                if previous != page:
                    findings.append(f"identical rendered preview: {filename(previous)}")
                if row["ink_fraction"] < 0.001:
                    findings.append("nearly blank preview")
                footer = row["printed_footer_ocr"]
                if re.fullmatch(r"[0-9]{1,5}", footer) and int(footer) != page:
                    findings.append(f"verify OCR footer {footer} against file number")
                row["review"] = " | ".join(findings)
            else:
                failure_writer.writerow(row)
                failures.flush()
            writer.writerow(row)
            report.flush()
            rows.append(row)
    return rows


def image_hashes(page):
    return sorted(hashlib.sha256(page.parent.xref_stream_raw(image[0])).digest()
                  for image in page.get_images())


def merge(root, name, rows, bookmarks, metadata=None):
    expected = [row["preview_sha256"] for row in rows]
    with tempfile.TemporaryDirectory(dir=root) as directory:
        temporary = Path(directory) / name
        with fitz.open() as merged:
            for row in rows:
                path = root / "originals" / row["filename"]
                with fitz.open(path) as source:
                    merged.insert_pdf(source)
            printed = [row["page"] for row in rows]
            merged.set_page_labels([
                {"startpage": index, "style": "D", "firstpagenum": number}
                for index, number in enumerate(printed)
                if index == 0 or number != printed[index - 1] + 1
            ])
            if bookmarks:
                merged.set_toc(bookmarks)
            if metadata:
                merged.set_metadata(metadata)
            merged.save(temporary, garbage=0, deflate=False)
        with fitz.open(temporary) as merged:
            if merged.is_repaired or len(merged) != len(expected):
                raise ValueError(f"Incorrect merged PDF page count: {name}")
            for index, page in enumerate(merged):
                pixmap = page.get_pixmap(matrix=fitz.Matrix(0.5, 0.5), colorspace=fitz.csGRAY)
                digest = hashlib.sha256(
                    f"{pixmap.width}x{pixmap.height}:".encode() + pixmap.samples
                ).hexdigest()
                if digest != expected[index]:
                    raise ValueError(f"Merged rendering differs at {rows[index]['filename']}")
                with fitz.open(root / "originals" / rows[index]["filename"]) as source:
                    if image_hashes(page) != image_hashes(source[0]) or page.get_text() != source[0].get_text():
                        raise ValueError(f"Merged image streams or text differ at {rows[index]['filename']}")
        temporary.replace(root / name)


def archive_originals(root, rows, name):
    with tempfile.TemporaryDirectory(dir=root) as directory:
        temporary = Path(directory) / name
        with ZipFile(temporary, "w", compression=ZIP_STORED) as archive:
            for row in rows:
                name = row["filename"]
                archive.write(root / "originals" / name, name)
        with ZipFile(temporary) as archive:
            bad_entry = archive.testzip()
            if bad_entry:
                raise ValueError(f"ZIP verification failed: {bad_entry}")
            for row in rows:
                if hashlib.sha256(archive.read(row["filename"])).hexdigest() != row["sha256"]:
                    raise ValueError(f"ZIP hash mismatch: {row['filename']}")
        temporary.replace(root / temporary.name)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path, help="Output directory")
    scope = parser.add_mutually_exclusive_group(required=True)
    scope.add_argument("--known", action="store_true", help="Use only supplied evidence links")
    scope.add_argument("--last", type=int, help="Last file number in the audited scope")
    parser.add_argument("--delay", type=float, default=2.0, help="Seconds between requests (minimum 2)")
    parser.add_argument("--host", choices=["www.dpm.org.cn", "img.dpm.org.cn"],
                        default="www.dpm.org.cn", help="Official Palace Museum host")
    parser.add_argument("--offline", action="store_true", help="Audit existing PDFs without HTTP requests")
    parser.add_argument("--partial", action="store_true",
                        help="Create clearly labeled partial outputs for an incomplete source or range")
    parser.add_argument("--article", type=int, nargs=2, metavar=("FIRST", "LAST"),
                        help="Verified first and last article file numbers")
    parser.add_argument("--bookmarks", type=Path, help="Optional JSON list of [level, title, file number]")
    args = parser.parse_args()
    if args.last is not None and not 1 <= args.last <= 99999:
        parser.error("--last must be between 1 and 99999")
    if args.delay < 2:
        parser.error("--delay must be at least 2")
    if (args.article or args.bookmarks) and args.last is None:
        parser.error("--article and --bookmarks require --last")
    if args.partial and args.last is None:
        parser.error("--partial requires --last")
    if args.article and not 1 <= args.article[0] <= args.article[1] <= args.last:
        parser.error("Article range must fall within the publication")
    pages = KNOWN if args.known else range(1, args.last + 1)
    args.root.mkdir(parents=True, exist_ok=True)
    with (args.root / ".run.lock").open("a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        rows = audit(args.root, pages, args.delay, download=not args.offline, site=f"https://{args.host}")
        good = [row for row in rows if row["status"] in {"cached", "downloaded"}]
        print(f"{len(good)}/{len(rows)} PDFs verified; see verification.csv and failed_pages.csv", flush=True)
        if args.article:
            first, last = args.article
            article = [row for row in good if first <= row["page"] <= last]
            if len(article) == last - first + 1:
                merge(args.root, "清宫水法.pdf", article, [[1, "清宫水法", 1]], {
                    "title": "清宫水法",
                    "author": "刘月芳",
                    "subject": "《清代宫史求实》，191–197 页。扫描来源：故宫博物院网站 https://www.dpm.org.cn/building/talk/224125.html",
                })
        complete = len(good) == len(rows)
        if args.last is not None and good and (complete or args.partial):
            marks = json.loads(args.bookmarks.read_text(encoding="utf-8")) if args.bookmarks else []
            positions = {row["page"]: index for index, row in enumerate(good, 1)}
            bookmarks = [[level, label, positions[page]] for level, label, page in marks if page in positions]
            suffix = "" if complete and not args.partial else "-partial"
            title = "清代宫史求实（原站可取得扫描页）" if suffix else "清代宫史求实"
            merge(args.root, f"publication{suffix}.pdf", good, bookmarks, {
                "title": title,
                "subject": f"扫描来源：故宫博物院网站 {BASE}/。详见同批次核验记录。",
            })
            archive_originals(args.root, good, f"originals{suffix}.zip")
    return 0 if complete else 1


if __name__ == "__main__":
    raise SystemExit(main())
