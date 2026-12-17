# 故宫博物院数字文献 2794 核验记录

## 原站访问与完成范围

云端通过 curl 请求 T00191_00.pdf 时，HTTPS 代理在 CONNECT 阶段返回 403。共享 Chromium 打开同一地址时显示 `ERR_TUNNEL_CONNECTION_FAILED`。脚本访问 `robots.txt` 也在代理处中断。这些结果无法判断故宫原站的状态或下载规则。已在 xfun 云环境草稿中申请仅放行 `www.dpm.org.cn`。

用户添加域名后复测：当前实例的配置修订 2 显示 `*.dpm.org.cn` 和 `*.dpm.org`，网络策略的应用状态为未知。运行中的代理诊断未列出故宫域名，并报告省略了部分域名模式。脚本的 robots.txt 检查和 T00191 的直接请求均仍收到 CONNECT 403，Chromium 重新加载仍显示 `ERR_TUNNEL_CONNECTION_FAILED`。环境草稿另有精确主机名 `www.dpm.org.cn`，目前等待保存、发布并在新实例验证。

本次从原站取得 0 份 PDF。用户报告 T00001 至 T00005、T00190、T00196 可在其浏览器访问，T00000 不可访问。T00191 是用户提供的疑似文章首页。见 [已知链接](known_links.csv)和[云端失败与未请求清单](failed_pages.csv)。清单仅覆盖已知链接，整本范围尚未核实。

## 出处追溯

《清宫水法》、刘月芳及 T00191 之间的对应关系目前均待原页核实。书名、编著者、出版地、出版社、出版年、ISBN、原书总页数、文章印刷起止页及 GB/T 7714 著录均待定。T00191 是数字文件编号，印刷页码须逐页读取。

恢复访问后，先读取封面、扉页、版权页、序言、目录及阅读器的末页信息，记录对应的文件编号。核阅 T00191 前后的印刷页码、篇名、署名、续文和下一篇开头，并用阅读器末页、封底及正文终点核对整本文件范围。原始扫描、合并本、文章单篇、书签及 OCR 版均待取得原始 PDF 后制作。

[故宫原站疑似文章首页](https://www.dpm.org.cn/Uploads/pdf/2794/T00191_00.pdf)

## 可续跑脚本

在当前云环境中，Python 已安装 PyMuPDF（导入名 `fitz`）。从本目录执行下列命令可获取已知页，并将源文件和运行日志保存到仓库外。

```bash
python3 dpm_2794.py /workspace/scratch/dpm-2794 --known
```

确认完整范围和文章边界后，将环境变量 `DPM_LAST_FILE`、`DPM_ARTICLE_FIRST_FILE`、`DPM_ARTICLE_LAST_FILE` 分别设为核实后的十进制文件编号，再执行：

```bash
python3 dpm_2794.py /workspace/scratch/dpm-2794 \
  --last "$DPM_LAST_FILE" \
  --article "$DPM_ARTICLE_FIRST_FILE" "$DPM_ARTICLE_LAST_FILE"
```

脚本先检查 robots.txt，之后以至少两秒间隔顺序请求，每次写入一份经验证的原始 PDF。重新运行会复核并跳过有效本地文件。遇到访问限制或限流会中止后续请求。支持用 `--offline` 对手工下载并保存到输出目录 `originals/` 的 PDF 执行离线核验。每次运行生成 `verification.csv` 和 `failed_pages.csv`。

完整范围通过后才生成 `publication.pdf` 和 `originals.zip`。给定且集齐文章范围时生成 `清宫水法.pdf`。合并直接复制源 PDF 页面，并逐页比对合并前后的灰度预览哈希。ZIP 检查每份文件的 SHA-256。报告标出字节重复、预览重复和疑似空白页，仍须人工核查印刷页码、顺序及原书留白。可通过 `--bookmarks` 提供经人工核对的书签 JSON，每项依次为层级（从 1 起）、标题、文件编号。若站方明确禁止自动下载，请使用原站允许的人工访问方式。
