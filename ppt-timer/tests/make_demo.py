"""Build the optional offline four-slide TalkTimer check with python-pptx 1.0."""
from pathlib import Path
from pptx import Presentation
from pptx.util import Pt
from pptx.dml.color import RGBColor
from pptx.enum.shapes import MSO_SHAPE
from pptx.enum.text import MSO_ANCHOR, PP_ALIGN

deck = Presentation()
deck.slide_width, deck.slide_height = Pt(960), Pt(540)
navy = "12304B"
aqua = "00796F"

def label(slide, s, x, y, w, h, size, color=navy, bold=False, right=False):
    box = slide.shapes.add_textbox(Pt(x), Pt(y), Pt(w), Pt(h))
    frame = box.text_frame
    frame.margin_left = frame.margin_right = frame.margin_top = frame.margin_bottom = 0
    frame.word_wrap = False
    frame.auto_size = None
    frame.vertical_anchor = MSO_ANCHOR.MIDDLE
    p = frame.paragraphs[0]
    p.alignment = PP_ALIGN.RIGHT if right else PP_ALIGN.LEFT
    r = p.add_run()
    r.text = s
    r.font.name, r.font.size, r.font.bold = "Microsoft YaHei", Pt(size), bold
    r.font.color.rgb = RGBColor.from_string(color)
    return box

def line(slide, x, y, w, h, color):
    obj = slide.shapes.add_shape(MSO_SHAPE.RECTANGLE, Pt(x), Pt(y), Pt(w), Pt(h))
    obj.fill.solid()
    obj.fill.fore_color.rgb = RGBColor.from_string(color)
    obj.line.fill.background()

pages = [
    ("先看计时是否开始", "按 F5 后，右上方的倒计时应开始走动。", "保留“受保护的视图”，无需启用编辑。"),
    ("避让本页文字", "右上方有一行会议名称。", "计时器应移到附近的空白处，避开会议名称。"),
    ("避让版式文字", "这次会议名称来自幻灯片版式。", "留意右上角，确认计时器没有挡住版式中的文字。"),
    ("检查是否回到原位", "这一页已经移除了会议名称。", "计时器应回到原位。按 Esc 退出，短时间内再放映可检查续计。")
]
for i, (heading, main, hint) in enumerate(pages):
    slide = deck.slides.add_slide(deck.slide_layouts[5 if i==2 else 6])
    for shape in list(slide.shapes):
        shape._element.getparent().remove(shape._element)
    label(slide,"TalkTimer    /    放映测试",38,16,330,26,14,aqua,True)
    line(slide,38,55,884,1,"D6E4E5")
    if i in (1,2):
        item=label(slide,"2026 年度学术交流会议  ·  专题报告",588,15,356,29,18,"111111",True,True)
        if i==2:
            item._element.nvSpPr.cNvPr.set("id","201")
            slide.slide_layout.shapes._spTree.insert_element_before(item._element,'p:extLst')
    label(slide,"%02d  /  04"%(i+1),70,145,240,25,16,aqua,True)
    label(slide,heading,68,182,800,64,37,navy,True)
    label(slide,main,70,264,810,42,23)
    label(slide,hint,70,313,845,36,17,"42617B")
    for j in range(4):
        line(slide,70+207*j,471,197,4,aqua if j<=i else "DCE9EA")

deck.core_properties.title="TalkTimer · 放映与避让测试"
deck.core_properties.author="TalkTimer"
deck.save(Path(__file__).with_name("TalkTimer-Check.pptx"))
