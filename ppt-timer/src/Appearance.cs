using System;
using System.Drawing;

namespace TalkTimer
{
    internal enum BackgroundKind { Normal, Dark, Complex, Light }

    // Keep only block statistics between scans. The pixels themselves stay local to the scan.
    internal sealed class BackgroundStats
    {
        const int Block=16;
        readonly Rectangle view;
        readonly int stride;
        readonly int[] sums,squares,counts;
        public BackgroundStats(Rectangle roi)
        {
            view=roi;
            stride=(roi.Width+Block-1)/Block;
            int n=stride*((roi.Height+Block-1)/Block);
            sums=new int[n]; squares=new int[n]; counts=new int[n];
        }
        public void Add(int x,int y,int brightness)
        {
            int i=y/Block*stride+x/Block;
            sums[i]+=brightness;
            squares[i]+=brightness*brightness;
            counts[i]++;
        }
        public BackgroundKind At(Rectangle window,BackgroundKind last)
        {
            var r=Rectangle.Intersect(view,window);
            if (r.Width<=0 || r.Height<=0) return BackgroundKind.Normal;
            double total=0, square=0;
            int n=0;
            for (int y=(r.Top-view.Top)/Block;y*Block<r.Bottom-view.Top;y++)
            for (int x=(r.Left-view.Left)/Block;x*Block<r.Right-view.Left;x++)
            {
                int i=y*stride+x;
                total+=sums[i]; square+=squares[i]; n+=counts[i];
            }
            if (n<8) return last;
            double mean=total/n;
            double threshold=last==BackgroundKind.Complex ? 35 : 46;
            if (square/n-mean*mean>threshold*threshold) return BackgroundKind.Complex;
            if (mean<(last==BackgroundKind.Dark ? 99 : 80)) return BackgroundKind.Dark;
            if (mean>(last==BackgroundKind.Light ? 175 : 192)) return BackgroundKind.Light;
            return BackgroundKind.Normal;
        }
    }

    // The timer keeps ticking. Only its presentation changes, with a single
    // switch of coordinates while the whole window is transparent.
    internal sealed class MoveTransition
    {
        const int OutMs=320, InMs=420;
        long start,showAt;
        bool checkedGap;
        Rectangle origin;
        Appearance previous;
        int previousClassic;
        public bool Active { get; private set; }
        public bool Animating(long now)
        {
            return Active && (now<start+OutMs || now>=showAt);
        }
        public void Cancel() { Active=false; }
        public bool CheckGap(long now)
        {
            if (!Active || checkedGap || now<showAt-300 || now>=showAt) return false;
            checkedGap=true;
            return true;
        }
        public void Begin(long now,int seconds,Rectangle from,Appearance style,int classic)
        {
            Active=seconds>0;
            checkedGap=false;
            start=now;
            showAt=now+OutMs+Math.Min(2,seconds)*1000;
            origin=from;
            previous=style;
            previousClassic=classic;
        }
        static byte Ease(double t)
        {
            return (byte)Math.Round(255*t*t*(3-2*t));
        }
        public byte Frame(long now,bool interrupt,ref Rectangle target,ref Appearance style,ref int classic)
        {
            if (interrupt || now>=showAt+InMs) Active=false;
            if (!Active) return 255;
            if (now<start+OutMs)
            {
                target=origin;
                style=previous;
                classic=previousClassic;
                return Ease(1-Math.Max(0,now-start)/(double)OutMs);
            }
            if (now<=showAt) return 0;
            return Ease((now-showAt)/(double)InMs);
        }
    }

    internal struct Appearance
    {
        public readonly int Panel,Digits;
        public readonly bool DarkInk;
        public Appearance(int panel,int digits,bool darkInk=false)
        {
            Panel=Math.Max(1,Math.Min(100,panel));
            Digits=Math.Max(1,Math.Min(100,digits));
            DarkInk=darkInk;
        }
        public static Appearance Select(Options o,Face face,BackgroundKind bg,double overlap,bool hover,bool labelled)
        {
            if (hover) return new Appearance(100,100);
            if (face.Tone==Tone.Critical || face.Tone==Tone.Due || face.Tone==Tone.Over)
                return new Appearance(85,100);
            if (face.Tone==Tone.Warning) return new Appearance(70,100);
            if (labelled) return new Appearance(70,100);
            if (face.Pulse) return new Appearance(60,100);
            int panel=o.Panel, digits=o.Ink;
            if (bg==BackgroundKind.Dark) panel=Math.Min(10,panel);
            if (bg==BackgroundKind.Complex) { panel=Math.Min(15,panel); digits=Math.Min(45,digits); }
            if (overlap>0)
            {
                // Reduce obstruction immediately, then scale down to the user's floor.
                double weight=Math.Min(1,.45+overlap);
                panel=(int)Math.Round(panel+(Math.Min(panel,o.MinPanel)-panel)*weight);
                digits=(int)Math.Round(digits+(Math.Min(digits,o.MinInk)-digits)*weight);
            }
            return new Appearance(panel,digits,bg==BackgroundKind.Light && panel<=20);
        }
        // Build premultiplied BGRA directly from a grayscale text coverage mask.
        public int[] Compose(int[] mask,int width,int height,Color ink)
        {
            int[] result=new int[mask.Length];
            int pa=(Panel*255+50)/100, da=(Digits*255+50)/100;
            Color fg=DarkInk ? Color.FromArgb(17,24,35) : ink;
            int radius=Math.Min(width,height)/6;
            int panelColor=Pixel(0,pa,da,fg), glyph=Pixel(255,pa,da,fg);
            for (int y=0;y<height;y++)
            {
                int dy=Math.Max(0,radius-Math.Min(y+1,height-y));
                for (int x=0;x<width;x++)
                {
                    int dx=Math.Max(0,radius-Math.Min(x+1,width-x));
                    if (dx*dx+dy*dy>radius*radius) continue;
                    int i=y*width+x;
                    int m=(mask[i]>>8)&255;
                    result[i]=m==0 ? panelColor : m==255 ? glyph : Pixel(m,pa,da,fg);
                }
            }
            return result;
        }
        static int Pixel(int mask,int pa,int da,Color fg)
        {
            int paper=pa*(255-mask), text=da*mask;
            int a=(paper+text+127)/255;
            int r=(17*paper+fg.R*text+32512)/65025;
            int g=(24*paper+fg.G*text+32512)/65025;
            int b=(35*paper+fg.B*text+32512)/65025;
            return (a<<24)|(r<<16)|(g<<8)|b;
        }
    }
}
