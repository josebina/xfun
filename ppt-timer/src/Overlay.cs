using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TalkTimer
{
    internal sealed class Overlay : Form
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,
            int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ExStyle |= 0x08000080; return p; }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }
            if (m.Msg == 0x02E0) dirty = true;
            base.WndProc(ref m);
        }
        public void Raise()
        {
            SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
        }

        bool dragging, hover, dirty = true;
        Point grab;
        Rectangle area, lastHome, lastArea, placement;
        SlideMap lastMap, visual;
        long nextScan;
        IntPtr lastSlide;
        public bool Scanning { get { return visual!=null; } }
        Avoidance lastMode;
        bool fade;
        string digits, caption;
        int fontSize;
        Tone tone;
        public event Action<double,double> Moved;
        public event Action<int> Zoom;

        public Overlay(ContextMenuStrip menu)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(17, 24, 35);
            ContextMenuStrip = menu;
            Cursor = Cursors.SizeAll;
            MouseEnter += delegate { hover = true; };
            MouseLeave += delegate { hover = false; };
            MouseDown += (s,e) => { if (e.Button == MouseButtons.Left) { dragging = Capture = true; grab = e.Location; } };
            MouseMove += delegate {
                if (dragging) Location = new Point(
                    Math.Max(area.Left, Math.Min(area.Right-Width, Cursor.Position.X-grab.X)),
                    Math.Max(area.Top, Math.Min(area.Bottom-Height, Cursor.Position.Y-grab.Y)));
            };
            MouseUp += delegate { if (dragging) Capture = false; };
            MouseCaptureChanged += delegate {
                if (!dragging || Capture) return;
                dragging = false;
                Moved((Left-area.Left)/(double)Math.Max(1,area.Width-Width),
                      (Top-area.Top)/(double)Math.Max(1,area.Height-Height));
            };
            MouseWheel += (s,e) => Zoom(Math.Sign(e.Delta));
        }

        public void Display(Rectangle bounds, Options o, Face face, string label, bool protect, SlideMap map, IntPtr slide, long now, bool idle)
        {
            area = bounds;
            if (!Visible) Location = area.Location;
            double scale;
            try { scale=GetDpiForWindow(Handle)/96.0; }
            catch (EntryPointNotFoundException) { using (Graphics g=CreateGraphics()) scale=g.DpiX/96.0; }
            int w = Math.Min(area.Width, (int)(o.Width*scale));
            int h = Math.Min(area.Height, (int)(w*.46));
            var home=new Rectangle(area.Left+(int)((area.Width-w)*o.X),area.Top+(int)((area.Height-h)*o.Y),w,h);
            Avoidance mode=protect ? o.Avoid : Avoidance.Off;
            bool reset=lastHome!=home || lastArea!=area || lastMode!=mode || lastSlide!=slide;
            bool scan=protect && o.LocalScan && slide!=IntPtr.Zero;
            bool changed=reset || lastMap!=map || (!scan && visual!=null);
            if (reset || !scan) { nextScan=0; visual=null; }
            if (scan && idle && !dragging && !hover && now>=nextScan)
            {
                nextScan=now+750;
                try
                {
                    var result=LocalEdges.Read(slide,Handle,area,home,Visible ? Bounds : Rectangle.Empty,Opacity);
                    if (result!=null) { visual=result; changed=true; }
                }
                catch (System.ComponentModel.Win32Exception) { }
                catch (ExternalException) { }
                catch (ArgumentException) { }
            }
            if (changed)
            {
                lastHome=home; lastArea=area; lastMap=map; lastMode=mode; lastSlide=slide;
                SlideMap combined=map;
                if (visual!=null)
                {
                    combined=new SlideMap(area,area.Width,area.Height);
                    if (map!=null) combined.Text.AddRange(map.Text);
                    combined.Text.AddRange(visual.Text);
                }
                fade=mode!=Avoidance.Off && combined==null;
                // Stay put if the original anchor is still obstructed and this position is clear.
                if (reset || mode!=Avoidance.Move || combined==null || combined.Clear(home) || !combined.Clear(placement))
                    placement=combined==null ? home : combined.Place(home,area,mode,out fade);
            }
            if (!dragging && Bounds!=placement) Bounds=placement;
            int size = (int)(o.Font * scale);
            if (dirty || digits != face.Digits || caption != label || tone != face.Tone || fontSize != size)
            {
                digits = face.Digits; caption = label; tone = face.Tone; fontSize = size;
                dirty = false;
                Invalidate();
            }
            double target = hover || dragging ? 1 : SlideMap.Alpha(face,o,fade && label=="")/100.0;
            if (!Visible) { Opacity = target; Show(); }
            else if (Math.Abs(Opacity-target) > .005)
                Opacity += Math.Max(-.22, Math.Min(.22, target-Opacity));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width < 16 || Height < 16) return;
            using (var path = new GraphicsPath())
            {
                int d = Height/3;
                path.AddArc(0,0,d,d,180,90); path.AddArc(Width-d,0,d,d,270,90);
                path.AddArc(Width-d,Height-d,d,d,0,90); path.AddArc(0,Height-d,d,d,90,90);
                path.CloseFigure();
                Region = new Region(path);
            }
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (digits == null) return;
            Color ink = tone == Tone.Normal ? Color.White : tone == Tone.Warning ? Color.FromArgb(255,207,92) :
                tone == Tone.Over ? Color.FromArgb(255,150,104) : Color.FromArgb(255,100,107);
            int band = caption == "" ? 0 : Height/4;
            float px = Math.Min(fontSize, Math.Min((Height-band)*.88f, Width*1.54f/digits.Length));
            const TextFormatFlags align = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            using (var font = new Font("Consolas", Math.Max(1,px), FontStyle.Bold, GraphicsUnit.Pixel))
                TextRenderer.DrawText(e.Graphics,digits,font,new Rectangle(0,0,Width,Height-band),ink,align);
            if (band > 0)
                using (var font = new Font("Microsoft YaHei UI",Math.Max(1,band*.7f),GraphicsUnit.Pixel))
                    TextRenderer.DrawText(e.Graphics,caption,font,new Rectangle(0,Height-band-Height/20,Width,band),ink,align);
        }
    }
}
