using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TalkTimer
{
    // Analyze only the visible neighborhood of a known slide surface. No OCR, disk or network.
    internal static class LocalEdges
    {
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
        internal static SlideMap Read(IntPtr slide,IntPtr overlay,Rectangle area,Rectangle home,Rectangle timer,double opacity)
        {
            if (slide==IntPtr.Zero) return null;
            int radius=SlideMap.Radius(home,area);
            Rectangle roi=Rectangle.Intersect(Rectangle.Inflate(home,radius+12,Math.Min(radius,220)+12),Windows.View(slide));
            if (roi.Width<16 || roi.Height<16 || roi.Width*roi.Height>1600000) return null;
            IntPtr root=GetAncestor(slide,2);
            if (root==IntPtr.Zero) return null;
            // Don't analyze an unrelated foreground window after Alt+Tab.
            bool exposed=false;
            for (int y=0;y<3;y++)
            for (int x=0;x<3;x++)
            {
                var point=new Point(roi.Left+4+x*(roi.Width-8)/2,roi.Top+4+y*(roi.Height-8)/2);
                IntPtr above=GetAncestor(WindowFromPoint(point),2);
                if (above==root) exposed=true;
                else if (above!=overlay) return null;
            }
            if (!exposed) return null;
            using (var image=new Bitmap(roi.Width,roi.Height,PixelFormat.Format32bppRgb))
            {
                using (var g=Graphics.FromImage(image))
                    g.CopyFromScreen(roi.Location,Point.Empty,roi.Size,CopyPixelOperation.SourceCopy);
                var data=image.LockBits(new Rectangle(Point.Empty,roi.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
                try
                {
                    var pixels=new int[roi.Width*roi.Height];
                    Marshal.Copy(data.Scan0,pixels,0,pixels.Length);
                    return Analyze(pixels,roi,timer,opacity);
                }
                finally { image.UnlockBits(data); }
            }
        }

        static int Light(int rgb)
        {
            return (((rgb>>16)&255)*3+((rgb>>8)&255)*6+(rgb&255))/10;
        }

        // Require repeated strokes on several rows. A single flat color boundary isn't text.
        // Account for the strongest contrast that the translucent timer itself could add.
        internal static SlideMap Analyze(int[] pixels,Rectangle roi,Rectangle timer,double opacity)
        {
            var map=new SlideMap(roi,roi.Width,roi.Height);
            int ownThreshold=Math.Max(42,(int)(opacity*240)+10);
            int columns=(roi.Width+23)/24;
            int[] rows=new int[columns];
            for (int top=0;top<roi.Height;top+=12)
            {
                Array.Clear(rows,0,columns);
                int end=Math.Min(top+12,roi.Height);
                for (int y=top;y<end;y+=2)
                {
                    int line=y*roi.Width, screenY=roi.Top+y;
                    bool timerRow=screenY>=timer.Top && screenY<timer.Bottom;
                    for (int col=0;col<columns;col++)
                    {
                        int jumps=0;
                        int right=Math.Min((col+1)*24,roi.Width);
                        for (int x=col*24+2;x<right;x++)
                        {
                            int sx=roi.Left+x;
                            bool inside=timerRow && sx>=timer.Left && sx<timer.Right;
                            if (timerRow && (Math.Abs(sx-timer.Left)<3 || Math.Abs(sx-timer.Right)<3)) continue;
                            int delta=Light(pixels[line+x])-Light(pixels[line+x-2]);
                            if (Math.Abs(delta)<(inside ? ownThreshold : 42)) continue;
                            if (++jumps>=3) { rows[col]++; break; }
                            x++;
                        }
                    }
                }
                for (int col=0;col<columns;col++)
                {
                    if (rows[col]<2) continue;
                    int first=col;
                    while (col+1<columns && rows[col+1]>=2) col++;
                    map.Text.Add(new Rectangle(roi.Left+first*24-5,roi.Top+top-4,(col-first+1)*24+10,20));
                }
            }
            return map;
        }
    }
}
