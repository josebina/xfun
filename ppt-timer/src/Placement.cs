using System;
using System.Collections.Generic;
using System.Drawing;

namespace TalkTimer
{
    public enum Avoidance { Move, Fade, Off }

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
                int best=radius*radius+1;
                int extent=radius/step*step;
                var result=home;
                int vertical=Math.Min(extent,220/step*step);
                for (int dy=-vertical;dy<=vertical;dy+=step)
                for (int dx=-extent;dx<=extent;dx+=step)
                {
                    int x=Math.Max(area.Left,Math.Min(area.Right-home.Width,home.Left+dx));
                    int y=Math.Max(area.Top,Math.Min(area.Bottom-home.Height,home.Top+dy));
                    int dist=(x-home.Left)*(x-home.Left)+(y-home.Top)*(y-home.Top);
                    if (dist>=best) continue;
                    var candidate=new Rectangle(x,y,home.Width,home.Height);
                    if (Clear(candidate)) { best=dist; result=candidate; }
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
