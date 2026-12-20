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
        internal static SlideMap Read(IntPtr slide,IntPtr overlay,Rectangle area,Rectangle home,Rectangle timer,double opacity,int[] frame)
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
                return Analyze(Pixels(image),roi,timer,opacity,frame);
            }
        }

        // Both buffers use the same top-down 32-bit pixel format. Only the timer
        // painting is kept for subsequent scans, never the presentation pixels.
        internal static int[] Pixels(Bitmap image)
        {
            var data=image.LockBits(new Rectangle(Point.Empty,image.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try
            {
                var pixels=new int[image.Width*image.Height];
                Marshal.Copy(data.Scan0,pixels,0,pixels.Length);
                return pixels;
            }
            finally { image.UnlockBits(data); }
        }

        static int Light(int rgb)
        {
            return (((rgb>>16)&255)*3+((rgb>>8)&255)*6+(rgb&255))/10;
        }

        // The observed gradient is approximately (1-alpha)*slide + alpha*timer.
        // Also require contrast in the raw sample: some capture paths omit layered windows.
        static int Stroke(int delta,int[] frame,int index,double opacity)
        {
            if (frame==null || opacity>=.93)
                return Math.Abs(delta)>=Math.Max(42,(int)(opacity*240)+10) ? Math.Sign(delta) : 0;
            int own=Light(frame[index])-Light(frame[index-2]);
            double residual=delta-opacity*own;
            if (Math.Abs(delta)<17 || Math.Abs(residual)<Math.Max(14,32*(1-opacity))) return 0;
            return Math.Sign(residual);
        }

        internal static SlideMap Analyze(int[] pixels,Rectangle roi,Rectangle timer,double opacity,int[] frame=null)
        {
            var map=new SlideMap(roi,roi.Width,roi.Height);
            if (frame!=null && frame.Length!=timer.Width*timer.Height) frame=null;
            const int tile=12;
            int columns=(roi.Width+tile-1)/tile;
            int[] rows=new int[columns];
            int round=Math.Max(2,timer.Height/6);
            for (int top=0;top<roi.Height;top+=tile)
            {
                Array.Clear(rows,0,columns);
                int end=Math.Min(top+tile,roi.Height);
                for (int y=top;y<end;y+=2)
                {
                    int line=y*roi.Width, ty=roi.Top+y-timer.Top;
                    bool timerRow=ty>=0 && ty<timer.Height;
                    int margin=ty<round || ty>=timer.Height-round ? round : 3;
                    int prev=-100, sign=0, counted=-1;
                    for (int x=2;x<roi.Width;x++)
                    {
                        int tx=roi.Left+x-timer.Left;
                        bool inside=timerRow && tx>=0 && tx<timer.Width;
                        if (timerRow && (Math.Abs(tx)<margin || Math.Abs(tx-timer.Width)<margin)) continue;
                        int delta=Light(pixels[line+x])-Light(pixels[line+x-2]);
                        int edge=inside ? Stroke(delta,frame,ty*timer.Width+tx,opacity)
                                        : (Math.Abs(delta)>=34 ? Math.Sign(delta) : 0);
                        if (edge==0) continue;
                        // Match both sides of a stroke even across tile boundaries.
                        // One straight border or a smooth gradient does not qualify.
                        if (sign==-edge && x-prev<=36)
                        {
                            for (int c=Math.Max(counted+1,prev/tile);c<=x/tile;c++) rows[c]++;
                            counted=x/tile;
                        }
                        prev=x;
                        sign=edge;
                        x++;
                    }
                }
                for (int col=0;col<columns;col++)
                {
                    if (rows[col]<2) continue;
                    int first=col;
                    while (col+1<columns && rows[col+1]>=2) col++;
                    map.Text.Add(new Rectangle(roi.Left+first*tile-8,roi.Top+top-5,(col-first+1)*tile+16,tile+10));
                }
            }
            return map;
        }
    }
}
