"""Four widescreen slides for manual testing with PowerPoint. Requires python-pptx."""
from pathlib import Path
from pptx import Presentation
from pptx.util import Pt
from pptx.dml.color import RGBColor
from pptx.enum.text import MSO_ANCHOR, PP_ALIGN

p=Presentation()
p.slide_width,p.slide_height=Pt(960),Pt(540)

def text(s,content,x,y,w,h,size,color,bold=False,right=False):
    frame=s.shapes.add_textbox(Pt(x),Pt(y),Pt(w),Pt(h)).text_frame
    frame.margin_top=frame.margin_bottom=frame.margin_left=frame.margin_right=0
    frame.word_wrap=False
    frame.vertical_anchor=MSO_ANCHOR.MIDDLE
    frame.auto_size=None
    par=frame.paragraphs[0]
    par.alignment=PP_ALIGN.RIGHT if right else PP_ALIGN.LEFT
    r=par.add_run()
    r.text=content
    r.font.name="Microsoft YaHei"
    r.font.color.rgb=RGBColor.from_string(color)
    r.font.size=Pt(size)
    r.font.bold=bold

pages=[
    ("深色背景","观察右上角，数字应清晰，底板应更淡。"),
    ("遮挡确认与移位","标题出现后，计时器应先变淡，再换到空白处。"),
    ("密集内容","当附近没有完整空位时，观察计时器能否减少覆盖。"),
    ("空白恢复","默认会在原位置持续空白后回位。关闭自动回位可减少移动。")
]
for i,(title,note) in enumerate(pages):
    slide=p.slides.add_slide(p.slide_layouts[6])
    slide.background.fill.solid()
    slide.background.fill.fore_color.rgb=RGBColor.from_string("122639" if i==0 else "F6F9FA")
    ink="FFFFFF" if i==0 else "132C41"
    accent="83EACE" if i==0 else "007260"
    if i==1:
        text(slide,"年度研究成果交流会  ·  专题汇报",420,10,440,40,24,ink,True,True)
    if i==2:
        for row in range(9):
            for col in range(6):
                if col==4 and row in (1,4,7):
                    continue
                text(slide,"课题 %02d    第 %02d 组"%(row+1,col+1),40+150*col,6+22*row,145,21,14,ink)
    text(slide,"TalkTimer    /    放映测试     %02d    —    04"%(i+1),46,245,750,26,14,accent,True)
    text(slide,title,44,283,850,58,38,ink,True)
    text(slide,note,46,357,875,35,19,ink)
    text(slide,"把计时器放在右上方，移开鼠标，每页停留 5 秒。",46,466,850,28,14,accent)
p.core_properties.title="TalkTimer · 静默避让与透明度"
p.core_properties.author="TalkTimer"
p.save(Path(__file__).with_name("Quiet-Check.pptx"))
