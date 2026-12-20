using System;
using System.Collections.Generic;
using System.Drawing;

namespace TalkTimer
{
    public enum Avoidance { Move, Fade, Off }

    // Keep the current clear location during animation or a single missed scan.
    internal sealed class PlacementHistory
    {
        int clearSamples;
        public Rectangle Current { get; private set; }
        public bool Fade { get; private set; }

        public void Update(Rectangle home,Rectangle area,SlideMap map,Avoidance mode,bool reset,bool visualSample,bool fresh=true)
        {
            if (reset || mode!=Avoidance.Move || map==null || !map.Clear(Current)) clearSamples=0;
            else if (Current!=home)
            {
                if (!map.Clear(home)) { clearSamples=0; return; }
                if (visualSample && (!fresh || ++clearSamples<2)) return;
            }
            clearSamples=0;
            bool dim=mode!=Avoidance.Off && map==null;
            Current=map==null ? home : map.Place(home,area,mode,out dim);
            Fade=dim;
        }
    }

    internal class SlideMap
    {
        public readonly List<Rectangle> Text = new List<Rectangle>();
        public readonly Rectangle View;
        public readonly double Scale;
        readonly double x,y;
        public SlideMap(Rectangle view,double width,double height)
        {
            View=view;
            Scale=Math.Min(view.Width/width,view.Height/height);
            x=view.Left+(view.Width-width*Scale)/2;
            y=view.Top+(view.Height-height*Scale)/2;
        }
        public void Add(double left,double top,double width,double height)
        {
            if (width<=0 || height<=0) return;
            var r=Rectangle.FromLTRB((int)Math.Floor(x+left*Scale),(int)Math.Floor(y+top*Scale),
                (int)Math.Ceiling(x+(left+width)*Scale),(int)Math.Ceiling(y+(top+height)*Scale));
            r.Intersect(View);
            if (!r.IsEmpty) Text.Add(Rectangle.Inflate(r,6,6));
        }
        internal bool Clear(Rectangle r)
        {
            foreach (var box in Text) if (r.IntersectsWith(box)) return false;
            return true;
        }

        internal static int Radius(Rectangle home, Rectangle area)
        {
            // A long header can require several timer widths of horizontal travel.
            return Math.Min(520,Math.Max(home.Width,area.Width/4));
        }

        // Only look near the original anchor. Candidate order and tie-breaking are deterministic.
        public Rectangle Place(Rectangle home, Rectangle area, Avoidance mode, out bool fade)
        {
            fade=false;
            if (mode==Avoidance.Off || Clear(home)) return home;
            if (mode==Avoidance.Move)
            {
                int step=Math.Max(6,home.Height/8);
                int radius=Radius(home,area);
                int best=int.MaxValue;
                bool banner=home.Top-area.Top<=home.Height || area.Bottom-home.Bottom<=home.Height;
                int padding=Math.Min(14,Math.Max(6,home.Width/16));
                int extent=radius/step*step;
                var result=home;
                int vertical=Math.Min(extent,220/step*step);
                for (int dy=-vertical;dy<=vertical;dy+=step)
                for (int dx=-extent;dx<=extent;dx+=step)
                {
                    int x=Math.Max(area.Left,Math.Min(area.Right-home.Width,home.Left+dx));
                    int y=Math.Max(area.Top,Math.Min(area.Bottom-home.Height,home.Top+dy));
                    int horizontal=x-home.Left, verticalMove=y-home.Top;
                    int dist=horizontal*horizontal+verticalMove*verticalMove;
                    if (dist>radius*radius) continue;
                    // Near a header/footer, favor a clear gap on the same line over
                    // dropping into the next row. Still allow a shorter vertical move.
                    int score=dist+(banner ? verticalMove*verticalMove : 0);
                    if (score>=best) continue;
                    var candidate=new Rectangle(x,y,home.Width,home.Height);
                    if (!Clear(candidate)) continue;
                    if (!Clear(Rectangle.Inflate(candidate,padding,5)))
                        score+=home.Height*home.Height;
                    if (score<best) { best=score; result=candidate; }
                }
                if (result!=home) return result;
            }
            fade=true;
            return home;
        }

        public static int Alpha(Face face,Options o,bool fade)
        {
            return fade && face.Tone==Tone.Normal && !face.Pulse ?
                Math.Min(face.Alpha,o.FadeOpacity) : face.Alpha;
        }
    }
}
