using System;
using System.Collections.Generic;
using System.Drawing;

namespace TalkTimer
{
    public enum Avoidance { Move, Fade, Off }

    // Rectangle union on a four-pixel grid. A caption found by both Office and
    // screen sampling contributes only once. Prefix sums keep candidate queries O(1).
    internal sealed class CoverageGrid
    {
        const int Cell=4;
        readonly Rectangle region;
        readonly int stride;
        readonly int[] sums;

        internal CoverageGrid(Rectangle area,List<Rectangle> boxes)
        {
            region=area;
            stride=(area.Width+Cell-1)/Cell+1;
            int rows=(area.Height+Cell-1)/Cell+1;
            sums=new int[rows*stride];
            foreach (Rectangle box in boxes)
            {
                Rectangle r=Rectangle.Intersect(box,area);
                if (r.Width<=0 || r.Height<=0) continue;
                int l=(r.Left-area.Left)/Cell, t=(r.Top-area.Top)/Cell;
                int right=(r.Right-area.Left+Cell-1)/Cell, bottom=(r.Bottom-area.Top+Cell-1)/Cell;
                sums[t*stride+l]++; sums[t*stride+right]--;
                sums[bottom*stride+l]--; sums[bottom*stride+right]++;
            }
            // Accumulate the difference array, then replace it with binary occupancy sums.
            for (int y=0;y<rows;y++)
            {
                int row=0;
                for (int x=0;x<stride;x++)
                {
                    int i=y*stride+x;
                    row+=sums[i];
                    sums[i]=row+(y==0 ? 0 : sums[i-stride]);
                }
            }
            for (int y=rows-1;y>0;y--)
            for (int x=stride-1;x>0;x--)
            {
                int i=y*stride+x;
                sums[i]=sums[i-stride-1]>0 ? 1 : 0;
            }
            Array.Clear(sums,0,stride);
            for (int y=1;y<rows;y++)
            {
                sums[y*stride]=0;
                int row=0;
                for (int x=1;x<stride;x++)
                {
                    int i=y*stride+x;
                    row+=sums[i];
                    sums[i]=row+sums[i-stride];
                }
            }
        }

        public double Fraction(Rectangle r)
        {
            if (!region.Contains(r)) return 1;
            int l=(r.Left-region.Left)/Cell, t=(r.Top-region.Top)/Cell;
            int right=(r.Right-region.Left+Cell-1)/Cell, bottom=(r.Bottom-region.Top+Cell-1)/Cell;
            int count=sums[bottom*stride+right]-sums[t*stride+right]-sums[bottom*stride+l]+sums[t*stride+l];
            return count/(double)Math.Max(1,(right-l)*(bottom-t));
        }
    }

    internal sealed class PlacementHistory
    {
        long lastMove;
        int clearSamples, blockedSamples;
        public Rectangle Current { get; private set; }
        public double Overlap { get; private set; }
        public bool Fade { get { return Overlap>0; } }

        public void Update(Rectangle home, Rectangle area, SlideMap map, Avoidance mode, bool reset,
                           bool fresh, long now, bool returnHome)
        {
            if (reset || mode!=Avoidance.Move)
            {
                Current=home;
                lastMove=now-2400;
                blockedSamples=clearSamples=0;
            }
            if (map==null || mode==Avoidance.Off)
            {
                Overlap=mode==Avoidance.Off ? 0 : 1;
                blockedSamples=clearSamples=0;
                return;
            }

            Overlap=map.Coverage(Current,home,area);
            if (mode!=Avoidance.Move) return;
            if (Overlap==0)
            {
                blockedSamples=0;
                if (Current==home || !returnHome || !map.Clear(home)) { clearSamples=0; return; }
                if (!fresh || ++clearSamples<3 || now-lastMove<2400) return;
                Current=home;
            }
            else
            {
                clearSamples=0;
                // While verifying a possible obstruction keep the timer still and dim.
                if (!fresh || ++blockedSamples<2 || now-lastMove<2400) return;
                bool partial;
                var next=map.Place(home,area,mode,out partial);
                if (next==Current) return;
                double remaining=partial ? map.Coverage(next,home,area) : 0;
                if (partial && Overlap-remaining<.08) return;
                Current=next;
                Overlap=remaining;
            }
            blockedSamples=clearSamples=0;
            lastMove=now;
        }
    }

    internal class SlideMap
    {
        public BackgroundStats Background;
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

        CoverageGrid grid;
        int gridCount;
        Rectangle gridHome,gridArea;
        public double Coverage(Rectangle r,Rectangle home,Rectangle area)
        {
            if (Clear(r)) return 0;
            if (grid==null || gridCount!=Text.Count || gridHome!=home || gridArea!=area)
            {
                int radius=Radius(home,area);
                var region=Rectangle.Intersect(area,Rectangle.Inflate(home,radius,Math.Min(radius,220)));
                grid=new CoverageGrid(region,Text);
                gridHome=home; gridArea=area; gridCount=Text.Count;
            }
            return grid.Fraction(r);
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
                var partial=home;
                double least=1;
                int nearest=0;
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
                    if (!Clear(candidate))
                    {
                        if (best!=int.MaxValue) continue;
                        double overlap=Coverage(candidate,home,area);
                        if (overlap<least || (overlap==least && score<nearest))
                        {
                            partial=candidate; least=overlap; nearest=score;
                        }
                        continue;
                    }
                    if (!Clear(Rectangle.Inflate(candidate,padding,5)))
                        score+=home.Height*home.Height;
                    if (score<best) { best=score; result=candidate; }
                }
                if (result!=home) return result;
                fade=true;
                return partial;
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
