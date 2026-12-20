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
            get { var p = base.CreateParams; p.ExStyle |= 0x08000080; if (layered) p.ExStyle |= 0x80000; return p; }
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
        bool layered=true;
        public bool UsingLayers { get { return layered; } }
        Appearance lastStyle;
        BackgroundKind background;
        long arrived=-10000;
        Point grab;
        Rectangle area, lastHome, lastArea;
        SlideMap lastMap, visual;
        long nextScan, lastVisual;
        IntPtr lastSlide;
        public bool Scanning { get { return visual!=null; } }
        Avoidance lastMode;
        readonly PlacementHistory placement=new PlacementHistory();
        string digits, caption;
        int[] paintedFrame;
        Size paintedSize;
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
            bool fresh=false;
            bool scan=protect && o.LocalScan && slide!=IntPtr.Zero;
            bool changed=reset || lastMap!=map || (!scan && visual!=null);
            if (reset) { nextScan=0; visual=null; }
            if (!scan) visual=null;
            if (!scan && protect && idle && !dragging && !hover && now>=nextScan)
            {
                nextScan=now+600;
                fresh=changed=true;
            }
            if (scan && idle && !dragging && !hover && now>=nextScan)
            {
                nextScan=now+600;
                try
                {
                    var result=LocalEdges.Read(slide,Handle,area,home,Visible ? Bounds : Rectangle.Empty,Opacity,
                        Visible && paintedSize==ClientSize ? paintedFrame : null,layered);
                    if (result!=null) { visual=result; lastVisual=now; changed=true; fresh=true; }
                }
                catch (System.ComponentModel.Win32Exception) { }
                catch (ExternalException) { }
                catch (ArgumentException) { }
                if (!fresh && now-lastVisual>=1800)
                {
                    visual=null;
                    changed=fresh=true;
                }
            }
            if (changed && (reset || (idle && !dragging && !hover)))
            {
                lastHome=home; lastArea=area; lastMap=map; lastMode=mode; lastSlide=slide;
                SlideMap combined=map;
                if (visual!=null)
                {
                    combined=new SlideMap(area,area.Width,area.Height);
                    if (map!=null) combined.Text.AddRange(map.Text);
                    combined.Text.AddRange(visual.Text);
                }
                Rectangle previous=placement.Current;
                placement.Update(home,area,combined,mode,reset,fresh,now,o.ReturnHome);
                if (!reset && previous!=placement.Current && Visible && !dragging)
                    arrived=now;
                else if (reset) arrived=-10000;
                background=visual==null ? BackgroundKind.Normal :
                    visual.Background.At(placement.Current,background);
            }
            Rectangle target=dragging ? Bounds : placement.Current;
            int size=(int)(o.Font*scale);
            bool repaint=dirty || !Visible || Bounds!=target || digits!=face.Digits ||
                caption!=label || tone!=face.Tone || fontSize!=size;
            digits=face.Digits; caption=label; tone=face.Tone; fontSize=size;
            dirty=false;
            bool interactive=hover || dragging;
            int classic=interactive ? 100 : SlideMap.Alpha(face,o,placement.Fade && label=="");
            var style=o.SplitAlpha ? Appearance.Select(o,face,background,placement.Overlap,interactive,label!="")
                : new Appearance(classic,classic);
            style=style.Arrive(now-arrived,o.SoftArrival && !interactive && label=="");
            if (layered)
            {
                if (repaint || !style.Equals(lastStyle))
                {
                    if (Size!=target.Size) Size=target.Size;
                    if (DrawLayer(target,style))
                    {
                        lastStyle=style;
                        if (!Visible) Show();
                        return;
                    }
                    // A driver or remote desktop may reject per-pixel alpha. Create a
                    // fresh handle for the original uniform-opacity rendering path.
                    layered=false;
                    paintedFrame=null;
                    RecreateHandle();
                    UpdateRegion();
                    repaint=true;
                }
                else return;
            }
            if (Bounds!=target) Bounds=target;
            if (repaint) Invalidate();
            Opacity=classic/100.0;
            if (!Visible) Show();
        }

        bool DrawLayer(Rectangle target,Appearance style)
        {
            using (var mask=new Bitmap(target.Width,target.Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g=Graphics.FromImage(mask))
                {
                    g.Clear(Color.Black);
                    PaintFace(g,Color.White);
                }
                var frame=style.Compose(LocalEdges.Pixels(mask),mask.Width,mask.Height,InkColor());
                if (!LayerWindow.Draw(Handle,target,frame)) return false;
                paintedFrame=frame;
                paintedSize=mask.Size;
                return true;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            dirty=true;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            dirty=true;
            if (!layered) UpdateRegion();
        }

        void UpdateRegion()
        {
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
            if (layered || digits==null || Width<=0 || Height<=0) return;
            // Use the exact same rendered pixels for display and for rejecting our own strokes.
            using (var image=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g=Graphics.FromImage(image))
                {
                    g.Clear(BackColor);
                    PaintFace(g,InkColor());
                }
                paintedFrame=LocalEdges.Pixels(image);
                paintedSize=image.Size;
                e.Graphics.DrawImageUnscaled(image,0,0);
            }
        }

        Color InkColor()
        {
            return tone == Tone.Normal ? Color.White : tone == Tone.Warning ? Color.FromArgb(255,207,92) :
                tone == Tone.Over ? Color.FromArgb(255,150,104) : Color.FromArgb(255,100,107);
        }

        void PaintFace(Graphics g, Color ink)
        {
            int band = caption == "" ? 0 : Height/4;
            float px = Math.Min(fontSize, Math.Min((Height-band)*.88f, Width*1.54f/digits.Length));
            const TextFormatFlags align = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            using (var font = new Font("Consolas", Math.Max(1,px), FontStyle.Bold, GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,digits,font,new Rectangle(0,0,Width,Height-band),ink,align);
            if (band > 0)
                using (var font = new Font("Microsoft YaHei UI",Math.Max(1,band*.7f),GraphicsUnit.Pixel))
                    TextRenderer.DrawText(g,caption,font,new Rectangle(0,Height-band-Height/20,Width,band),ink,align);
        }
    }
}
