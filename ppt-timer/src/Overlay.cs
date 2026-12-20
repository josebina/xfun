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
        int lastClassic;
        byte lastAlpha=255;
        readonly MoveTransition transition=new MoveTransition();
        public bool Animating(long now) { return Visible && transition.Animating(now); }
        Point? ignoredPointer;
        Point dragStart;
        bool pin;
        Talk lastTalk;
        Point grab;
        Rectangle area, lastHome, lastArea;
        long nextScan;
        public bool Scanning { get; private set; }
        public bool Locked { get { return placement.Locked; } }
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
            MouseEnter += delegate { hover = ignoredPointer!=Cursor.Position; };
            MouseLeave += delegate { hover=false; ignoredPointer=null; };
            MouseDown += (s,e) => { if (e.Button == MouseButtons.Left) { dragStart=Location; dragging = Capture = true; grab = e.Location; } };
            MouseMove += delegate {
                if (ignoredPointer!=Cursor.Position) { ignoredPointer=null; hover=true; }
                if (dragging) Location = new Point(
                    Math.Max(area.Left, Math.Min(area.Right-Width, Cursor.Position.X-grab.X)),
                    Math.Max(area.Top, Math.Min(area.Bottom-Height, Cursor.Position.Y-grab.Y)));
            };
            MouseUp += delegate { if (dragging) Capture = false; };
            MouseCaptureChanged += delegate {
                if (!dragging || Capture) return;
                dragging = false;
                if (dragStart==Location) return;
                pin=true;
                Moved((Left-area.Left)/(double)Math.Max(1,area.Width-Width),
                      (Top-area.Top)/(double)Math.Max(1,area.Height-Height));
            };
            MouseWheel += (s,e) => Zoom(Math.Sign(e.Delta));
        }

        public void Recheck()
        {
            transition.Cancel();
            placement.Rearm();
            nextScan=0;
            Scanning=false;
        }

        public void Display(Rectangle bounds, Options o, Face face, string label, bool protect, SlideMap map,
                            IntPtr slide, Talk talk, SlideMarker marker, long now, bool idle)
        {
            area=bounds;
            if (!Visible) Location=area.Location;
            double scale;
            try { scale=GetDpiForWindow(Handle)/96.0; }
            catch (EntryPointNotFoundException) { using (Graphics g=CreateGraphics()) scale=g.DpiX/96.0; }
            int w=Math.Min(area.Width,(int)(o.Width*scale));
            int h=Math.Min(area.Height,(int)(w*.46));
            var home=new Rectangle(area.Left+(int)((area.Width-w)*o.X),area.Top+(int)((area.Height-h)*o.Y),w,h);
            Avoidance mode=protect ? o.Avoid : Avoidance.Off;
            // A window handle can disappear and return on the very same slide.
            bool reset=lastHome!=home || lastArea!=area || lastMode!=mode || lastTalk!=talk || pin;
            if (reset)
            {
                lastHome=home; lastArea=area; lastMode=mode; lastTalk=talk;
                transition.Cancel();
                placement.Start(home,marker,pin);
                pin=false;
                nextScan=0;
                Scanning=false;
            }
            else if (placement.Observe(marker))
            {
                nextScan=0;
                Scanning=false;
            }
            bool interrupt=!Visible || !idle || dragging || hover || label!="" ||
                face.Tone!=Tone.Normal || face.Pulse || o.MoveGapSeconds<=0;
            bool verify=!interrupt && placement.Locked && lastAlpha==0 && transition.CheckGap(now);
            bool scan=placement.WantsScan(marker,now) && !transition.Active && now>=nextScan;
            if (protect && (scan || verify) && idle && !dragging && !hover)
            {
                if (!verify) nextScan=now+(placement.Locked ? 900 : 600);
                Rectangle before=placement.Current;
                Rectangle anchor=o.ReturnHome && !placement.Locked ? home : before;
                SlideMap visual=null;
                if (o.LocalScan && slide!=IntPtr.Zero)
                {
                    try
                    {
                        visual=LocalEdges.Read(slide,Handle,area,anchor,Visible && !verify ? Bounds : Rectangle.Empty,Opacity,
                            Visible && !verify && paintedSize==ClientSize ? paintedFrame : null,layered);
                    }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (ExternalException) { }
                    catch (ArgumentException) { }
                }
                Scanning=visual!=null;
                SlideMap combined=map;
                if (visual!=null)
                {
                    combined=new SlideMap(area,area.Width,area.Height);
                    if (map!=null) combined.Text.AddRange(map.Text);
                    combined.Text.AddRange(visual.Text);
                }
                var stats=visual==null ? null : visual.Background;
                if (verify) placement.VerifyLanding(area,combined,stats);
                else if (placement.Locked) placement.Review(area,combined,mode,stats);
                else placement.Update(home,area,combined,mode,true,o.ReturnHome,stats);
                if (before!=placement.Current)
                {
                    ignoredPointer=Cursor.Position;
                    if (!interrupt && !verify) transition.Begin(now,o.MoveGapSeconds,before,lastStyle,lastClassic);
                    nextScan=now+3000;
                }
            }
            Rectangle target=dragging ? Bounds : placement.Current;
            int size=(int)(o.Font*scale);
            bool interactive=hover || dragging;
            int classic=interactive ? 100 : SlideMap.Alpha(face,o,placement.Fade && label=="");
            var style=o.SplitAlpha ? Appearance.Select(o,face,placement.Background,placement.Overlap,interactive,label!="")
                : new Appearance(classic,classic);
            byte alpha=transition.Frame(now,interrupt,ref target,ref style,ref classic);
            bool repaint=dirty || !Visible || Bounds!=target || digits!=face.Digits ||
                caption!=label || tone!=face.Tone || fontSize!=size;
            digits=face.Digits; caption=label; tone=face.Tone; fontSize=size;
            dirty=false;
            lastClassic=classic;
            if (layered)
            {
                if (repaint || !style.Equals(lastStyle) || alpha!=lastAlpha)
                {
                    if (Size!=target.Size) Size=target.Size;
                    if (DrawLayer(target,style,alpha))
                    {
                        lastStyle=style;
                        lastAlpha=alpha;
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
            // Apply zero opacity before moving the legacy window as well.
            lastAlpha=alpha;
            Opacity=classic*alpha/25500.0;
            if (Bounds!=target) Bounds=target;
            if (repaint) Invalidate();
            if (!Visible) Show();
        }

        bool DrawLayer(Rectangle target,Appearance style,byte alpha)
        {
            using (var mask=new Bitmap(target.Width,target.Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g=Graphics.FromImage(mask))
                {
                    g.Clear(Color.Black);
                    PaintFace(g,Color.White);
                }
                var frame=style.Compose(LocalEdges.Pixels(mask),mask.Width,mask.Height,InkColor());
                if (!LayerWindow.Draw(Handle,target,frame,alpha)) return false;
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
