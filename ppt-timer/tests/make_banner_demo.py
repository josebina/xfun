"""Rebuild with python-pptx, Pillow and Noto Sans CJK Bold."""
from io import BytesIO
from pathlib import Path
import os
from PIL import Image, ImageDraw, ImageFont
from pptx import Presentation
from pptx.util import Pt
from pptx.dml.color import RGBColor
from pptx.enum.text import MSO_ANCHOR

deck = Presentation()
deck.slide_width, deck.slide_height = Pt(960), Pt(540)
font_path = os.environ.get("CJK_BOLD", "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc")


def label(slide, text, x, y, w, size, color, bold=False):
    shape = slide.shapes.add_textbox(Pt(x), Pt(y), Pt(w), Pt(size*2))
    frame = shape.text_frame
    frame.vertical_anchor = MSO_ANCHOR.MIDDLE
    frame.margin_left = frame.margin_top = frame.margin_bottom = frame.margin_right = 0
    frame.word_wrap = False
    run = frame.paragraphs[0].add_run()
    run.text = text
    run.font.name = 'Microsoft YaHei'
    run.font.size = Pt(size)
    run.font.color.rgb = RGBColor.from_string(color)
    run.font.bold = bold


cases = [
    ("绿底浅色标题", "计时器应让开标题末尾，优先移到右侧的绿色空白区。"),
    ("白底深色标题", "检查标题末尾是否完整，再观察数字变化时窗口是否稳定。"),
    ("标题已移除", "让鼠标离开计时器，稍等片刻，确认窗口回到原位。"),
]
for i, (name, tip) in enumerate(cases):
    slide = deck.slides.add_slide(deck.slide_layouts[6])
    green = i != 1
    fill, ink = ("FFFFFF", "18312C") if green else ("78923D", "FFFFFF")
    slide.background.fill.solid()
    slide.background.fill.fore_color.rgb = RGBColor.from_string(fill)
    # Only a raster image at the top. No Office text bounds available for the header.
    banner = Image.new("RGB", (1920, 160), "#78923D" if green else "#FFFFFF")
    if i != 2:
        heading = "教学研讨会    /    课程设计与课堂实践专题报告"
        f = ImageFont.truetype(font_path, 72 if green else 60, index=2)
        draw = ImageDraw.Draw(banner)
        draw.text((1656 if green else 1684, 64 if green else 91), heading,
                  fill="white" if green else "#151515", font=f, anchor="rm")
    data = BytesIO()
    banner.save(data, format="PNG")
    slide.shapes.add_picture(data, 0, 0, width=Pt(960), height=Pt(80))
    label(slide, "TalkTimer   /   标题避让测试     0%d   —   03"%(i+1), 62, 145, 820, 15, ink)
    label(slide, name, 60, 186, 820, 36, ink, True)
    label(slide, tip, 62, 276, 842, 20, ink)
    label(slide, "建议开启“本地检测放映画面边缘”，将计时器放在右上方。", 62, 448, 840, 15, ink)

deck.core_properties.title = "TalkTimer · 标题避让测试"
deck.core_properties.author = "TalkTimer"
deck.save(Path(__file__).with_name("Banner-Check.pptx"))
