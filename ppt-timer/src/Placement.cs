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

    // SlideID is stable through builds, media playback, and COM cache refreshes.
    // Only compare like identifiers. Gaining or losing COM access isn't a page turn.
    internal struct SlideMarker
    {
        public int Id, Position;
        public bool Known { get { return Id>0 || Position>0; } }
        public bool Observe(SlideMarker next)
        {
            if (!next.Known) return false;
            bool changed=Id>0 && next.Id>0 ? Id!=next.Id :
                Position>0 && next.Position>0 && Position!=next.Position;
            if (!changed && Id>0 && next.Id==0)
            {
                Position=next.Position;
                return false;
            }
            this=next;
            return changed;
        }
    }

    internal sealed class PlacementHistory
    {
        int clearSamples,blockedSamples;
        bool sampled, pinned, moved;
        long missingSince=-1;
        int confirmations;
        Rectangle proposed;
        SlideMarker page;
        public bool Locked { get; private set; }
        public Rectangle Current { get; private set; }
        public double Overlap { get; private set; }
        public BackgroundKind Background { get; private set; }
        public bool Fade { get { return Overlap>0; } }

        // Re-arm in place. Do not bounce through home before selecting a destination.
        public void Rearm()
        {
            Locked=sampled=pinned=moved=false;
            confirmations=0;
            missingSince=-1;
            blockedSamples=clearSamples=0;
        }
        public bool Observe(SlideMarker marker)
        {
            if (!page.Observe(marker)) return false;
            Rearm();
            return true;
        }
        public void Start(Rectangle home,SlideMarker marker,bool manual)
        {
            Rearm();
            page=marker;
            Current=home;
            Background=BackgroundKind.Normal;
            Overlap=0;
            Locked=pinned=manual;
        }

        void Commit(Rectangle target,double overlap,BackgroundStats stats,bool locked)
        {
            moved=target!=Current;
            Current=target;
            Overlap=overlap;
            Background=stats==null ? BackgroundKind.Normal : stats.At(target,BackgroundKind.Normal);
            sampled=true;
            Locked=locked;
        }

        // A protected show may have a single HWND but no slide IDs for the whole talk.
        // Wait out short COM outages. A manually pinned position always takes priority.
        public bool WantsScan(SlideMarker marker,long now)
        {
            if (marker.Known) missingSince=-1;
            else if (missingSince<0) missingSince=now;
            if (!Locked) return true;
            if (pinned) return false;
            if (!moved && Fade) return true;
            if (missingSince>=0 && now-missingSince>=2400) return true;
            confirmations=0;
            return false;
        }

        // Only a persistent collision with a verified empty alternative can move
        // a locked timer. A change of background or a better partial fit cannot.
        public void Review(Rectangle area,SlideMap map,Avoidance mode,BackgroundStats stats)
        {
            if (!Locked || pinned || mode==Avoidance.Off) return;
            if (map==null) { confirmations=0; return; }
            Rectangle candidate=Current;
            bool blocked=!map.Clear(Current);
            if (blocked && mode==Avoidance.Move)
            {
                bool partial;
                Rectangle next=map.Place(Current,area,mode,out partial);
                if (!partial) candidate=next;
            }
            if (candidate==Current && blocked==Fade) { confirmations=0; return; }
            if (candidate!=proposed) { proposed=candidate; confirmations=0; }
            if (++confirmations<3) return;
            confirmations=0;
            double overlap=candidate==Current && blocked ? map.Coverage(Current,Current,area) : 0;
            Commit(candidate,overlap,stats,candidate!=Current || blocked);
        }

        // One last unobstructed measurement during the invisible part of a move.
        // Never expose the provisional target or start another fade.
        public void VerifyLanding(Rectangle area,SlideMap map,BackgroundStats stats)
        {
            if (!Locked || pinned || map==null || map.Clear(Current)) return;
            bool partial;
            Rectangle next=map.Place(Current,area,Avoidance.Move,out partial);
            if (!partial) Commit(next,0,stats,true);
            else
            {
                Overlap=map.Coverage(Current,Current,area);
                if (stats!=null) Background=stats.At(Current,Background);
            }
        }

        public void Update(Rectangle home,Rectangle area,SlideMap map,Avoidance mode,
                           bool fresh,bool returnHome,BackgroundStats stats=null)
        {
            if (Locked || !fresh || mode==Avoidance.Off) return;
            if (map==null)
            {
                clearSamples=blockedSamples=0;
                return;
            }
            // Do not change brightness while waiting for confirmation. Commit
            // destination, background and overlap together, once per slide visit.
            if (map.Clear(Current))
            {
                blockedSamples=0;
                if (++clearSamples<2) return;
                if (mode==Avoidance.Move && Current!=home && returnHome && map.Clear(home))
                    Commit(home,0,stats,true);
                else if (!sampled)
                    Commit(Current,0,stats,false);
                return;
            }
            clearSamples=0;
            if (++blockedSamples<2) return;
            Rectangle anchor=returnHome ? home : Current;
            double overlap=map.Coverage(Current,anchor,area);
            if (mode==Avoidance.Move)
            {
                bool partial;
                Rectangle next=map.Place(anchor,area,mode,out partial);
                double remaining=partial ? map.Coverage(next,anchor,area) : 0;
                if (next!=Current && (!partial || overlap-remaining>=.08))
                {
                    Commit(next,remaining,stats,true);
                    return;
                }
            }
            Commit(Current,overlap,stats,true);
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

        // Search around the supplied anchor. Candidate order and tie-breaking are deterministic.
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
