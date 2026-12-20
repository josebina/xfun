using System.Drawing;
using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using TalkTimer;

class Tests
{
    static int passed;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS " + name);
        passed++;
    }

    const string A = @"C:\a\Talk.pptx", B = @"C:\b\Talk.pptx";
    static string[] Empty = new string[0], Show = { A };
    static void NewCases()
    {
        var book=new Book();
        var d=new Detection();
        var edit=new WindowInfo { Handle=10, Pid=200, Title="Talk.pptx - PowerPoint", Front=true };
        var show=new WindowInfo { Handle=11, Pid=200, Title="PowerPoint 幻灯片放映 - [Talk.pptx]", Show=true, Device="screen", Front=true };
        var s=d.Merge(book,new[]{edit},null);
        book.Observe(100,s.Editor,s.Shows,s.Preferred);
        Check(book.Focus!="" && book.Current==null,"standby without COM");
        string temp=book.Focus;
        s=d.Merge(book,new[]{show,edit},new Snapshot());
        book.Observe(200,s.Editor,s.Shows,s.Preferred);
        Check(book.Current!=null && book.Focus==temp && s.Devices[temp]=="screen","native start before COM registration");
        var t=book.Current;
        var com=new Snapshot();
        com.Shows.Add(A);
        com.Handles[A]=11;
        s=d.Merge(book,new[]{show,edit},com);
        book.Observe(1200,s.Editor,s.Shows,s.Preferred);
        Check(book.Current==t && t.Key==A && t.Remaining(1200)==599000,"COM late binding preserves time");
        s=d.Merge(book,new[]{show,edit},null);
        book.Observe(2200,s.Editor,s.Shows,s.Preferred);
        Check(book.Current==t && book.Talks.Count==1 && t.InShow,"COM outage retains native identity");
        s=d.Merge(book,new[]{edit},null);
        book.Observe(3200,s.Editor,s.Shows,s.Preferred);
        Check(!t.InShow && book.Current==t,"native Esc");
        show.Handle=12;
        s=d.Merge(book,new[]{show,edit},null);
        book.Observe(4200,s.Editor,s.Shows,s.Preferred);
        Check(book.Current==t && t.Remaining(4200)==596000,"native reentry new HWND");
        var next=new WindowInfo { Handle=13, Pid=200, Title="第二场.pptx - PowerPoint" };
        var other=new WindowInfo { Handle=14, Pid=200, Title="PowerPoint Slide Show - [第二场.pptx]", Show=true, Front=true };
        s=d.Merge(book,new[]{edit,next,other},null);
        book.Observe(5200,s.Editor,s.Shows,s.Preferred);
        Check(book.Current!=t && book.Focus.Contains("第二场"),"native switch speakers");
        other.Title="PowerPoint Slide Show - [Talk.pptx]";
        s=d.Merge(book,new[]{edit,next,other},null);
        book.Observe(6200,s.Editor,s.Shows,s.Preferred);
        Check(book.Current==t,"new title on reused native HWND");
        Check(WindowInfo.Matches(A,"Talk [只读] - PowerPoint"),"read-only editor caption");
        var area=new Rectangle(-1920,0,1920,1080);
        var home=new Rectangle(-300,0,218,100);
        var map=new SlideMap(area,960,540);
        bool fade;
        Check(map.Place(home,area,Avoidance.Move,out fade)==home && !fade,"uncovered stays at home");
        map.Add(830,10,85,28);
        var moved=map.Place(home,area,Avoidance.Move,out fade);
        Check(moved!=home && !fade && area.Contains(moved) && !moved.IntersectsWith(map.Text[0]),"nearest clear space negative monitor");
        Check(map.Place(home,area,Avoidance.Fade,out fade)==home && fade,"fade only");
        Check(map.Place(home,area,Avoidance.Off,out fade)==home && !fade,"avoidance disabled");
        map.Add(0,0,960,540);
        Check(map.Place(home,area,Avoidance.Move,out fade)==home && fade,"no nearby room");
        var o=book.Settings;
        Check(SlideMap.Alpha(Face.At(174000,o),o,true)==18 && SlideMap.Alpha(Face.At(10000,o),o,true)==100 &&
            SlideMap.Alpha(Face.At(180000,o),o,true)==100,"fade preserves urgent and minute alerts");
        o.Opacity=100;
        Check(SlideMap.Alpha(Face.At(180000,o),o,true)==100 && SlideMap.Alpha(Face.At(176000,o),o,true)==18,"100 percent normal vs minute");
        using (var probe=new Probe())
        {
            var sample=new SlideMap(new Rectangle(0,0,1920,1080),960,540);
            var frame=new { HasText=-1, TextRange=new { BoundLeft=150, BoundTop=40, BoundWidth=100, BoundHeight=20 } };
            probe.Shape(sample,new { Visible=-1, Type=17, HasTextFrame=-1, TextFrame=frame, Rotation=0 });
            Check(sample.Text.Count==1 && sample.Text[0]==new Rectangle(294,74,212,52),"PowerPoint text range model");
            probe.Shape(sample,new { Visible=0 });
            probe.Shape(sample,new { Visible=-1, Type=17, HasTextFrame=-1, TextFrame=new { HasText=0 } });
            Check(sample.Text.Count==1,"empty and invisible shapes ignored");
            probe.Shape(sample,new { Visible=-1, Type=19, Left=10, Top=20, Width=90, Height=30 });
            Check(sample.Text.Count==2 && sample.Text[1].Width==192,"table bounds");
        }
        var narrow=new SlideMap(area,720,540);
        narrow.Add(0,0,720,540);
        Check(narrow.Text[0].Left==-1686 && narrow.Text[0].Right==-234,"4:3 pillarbox");
        Check(narrow.Place(new Rectangle(-1920,0,200,100),area,Avoidance.Move,out fade).Left==-1920 && !fade,"empty margin stays clear");
    }
    static void ProtectedCases()
    {
        var screen=new Rectangle(0,0,1920,1080);
        Check(!Windows.Full(new Rectangle(0,30,1920,1010),screen) &&
              !Windows.IsShow("pptframeclass","Talk.pptx [受保护的视图] - PowerPoint",false,true),"protected editor stays idle");
        Check(Windows.Full(screen,screen) && Windows.IsShow("unknown","",true,true),"protected full screen host");
        Check(!Windows.IsShow("unknown","",true,false) &&
              !Windows.IsShow("pptframeclass","PowerPoint 演讲者视图",true,true),"exclude other windows and speaker");
        var b=new Book();
        var d=new Detection();
        var edit=new WindowInfo { Pid=12,Handle=42,Front=true,Title="Talk.pptx [受保护的视图] - PowerPoint" };
        var show=new WindowInfo { Pid=17,Handle=99,Front=true,Title="",Device="projector",Show=true,ProtectedHost=true };
        var s=d.Merge(b,new[]{edit},null);
        b.Observe(100,s.Editor,s.Shows,s.Preferred);
        var key=b.Focus;
        Check(WindowInfo.Matches(A,edit.Title) && WindowInfo.Matches(A,"Talk.pptx [Protected View] - PowerPoint") &&
            key!="" && b.Current==null,"bilingual protected title and standby");
        edit.Front=false;
        s=d.Merge(b,new[]{edit,show},new Snapshot());
        b.Observe(200,s.Editor,s.Shows,s.Preferred);
        var talk=b.Current;
        Check(b.Focus==key && talk.InShow && s.Handles[key]==show.Handle && s.Devices[key]=="projector","protected blank cross-process show");
        s=d.Merge(b,new[]{edit},null);
        b.Observe(2200,s.Editor,s.Shows,s.Preferred);
        Check(!talk.InShow && b.Current==talk,"protected Esc");
        show.Handle++;
        s=d.Merge(b,new[]{show},null);
        b.Observe(3200,s.Editor,s.Shows,s.Preferred);
        Check(b.Current==talk && talk.InShow && talk.Remaining(3200)==597000,"protected reentry without visible editor");
        var com=new Snapshot();
        com.Shows.Add(A);
        s=d.Merge(b,new[]{edit,show},com);
        b.Observe(4200,s.Editor,s.Shows,s.Preferred);
        Check(b.Current==talk && b.Focus==A && talk.Remaining(4200)==596000,"enable editing without reset");
    }

    class Shapes
    {
        public int Count { get { return 2; } }
        public object this[int index]
        {
            get {
                if (index==1) return new { Visible=-1, Type=14 };
                return new { Visible=-1,Type=17,HasTextFrame=-1,Rotation=0,
                    TextFrame=new { HasText=-1,TextRange=new { BoundLeft=690,BoundTop=21,BoundWidth=257,BoundHeight=17 } } };
            }
        }
    }

    static void HeaderCases()
    {
        Rectangle area=new Rectangle(0,0,1920,1080);
        var header=new Rectangle(1380,42,514,34);
        var map=new SlideMap(area,960,540);
        using (var probe=new Probe()) probe.ReadLayer(map,new {Shapes=new Shapes()},true,-1);
        Check(map.Text.Count==1 && map.Text[0].Contains(header),"inherited header with master prompt ignored");
        foreach (int width in new[]{128,192})
        {
            var home=new Rectangle((int)((area.Width-width)*.89),0,width,(int)(width*.46));
            bool fade;
            var moved=map.Place(home,area,Avoidance.Move,out fade);
            Check(home.IntersectsWith(header) && !moved.IntersectsWith(header) && !fade,"master header at 89%, width "+width);
            var roi=new Rectangle(1040,0,880,320);
            foreach (double alpha in new[]{.18,.40,1.0})
            {
                foreach (bool letters in new[]{true,false})
                {
                    // Simulate high-contrast strokes in the supplied header geometry and white timer digits.
                    int[] rgb=new int[roi.Width*roi.Height];
                    for (int i=0;i<rgb.Length;i++)
                    {
                        int x=i%roi.Width+roi.X,y=i/roi.Width;
                        int l=letters && header.Contains(x,y) && (x%10<3 || x%27<2) ? 0 : 255;
                        if (home.Contains(x,y)) l=(int)(l*(1-alpha)+alpha*(x%19<5 && y>15 && y<home.Bottom-14 ? 255 : 24));
                        rgb[i]=l*65793;
                    }
                    var edges=LocalEdges.Analyze(rgb,roi,home,alpha);
                    moved=edges.Place(home,area,Avoidance.Move,out fade);
                    if (letters) Check(!moved.IntersectsWith(header) && !fade,"rendered header avoids at "+width+" alpha "+alpha);
                    else Check(moved==home && !fade,"no self avoidance "+width+" alpha "+alpha);
                }
            }
        }
        map.Add(0,76,960,160);
        bool dim;
        var anchor=new Rectangle(1537,0,192,88);
        var left=map.Place(anchor,area,Avoidance.Move,out dim);
        Check(left.Right<header.Left && left.Top==0 && !dim,"wide horizontal fallback when below occupied");
    }
    static int Blend(int bg,int fg,double opacity)
    {
        int mixed=0;
        for (int i=0;i<24;i+=8)
            mixed|=(int)Math.Round(((bg>>i)&255)*(1-opacity)+((fg>>i)&255)*opacity)<<i;
        return mixed;
    }

    // Model wide, widely spaced strokes on two 1920x1080 title bars. Never read a user's slide.
    static SlideMap Banner(Rectangle timer, int end, bool green, double alpha, bool layered, int phase)
    {
        var roi=new Rectangle(1040,0,880,320);
        int[] image=new int[roi.Width*roi.Height];
        int[] overlay=new int[timer.Width*timer.Height];
        var header=new Rectangle(80,green?27:68,Math.Max(0,end-80),green?80:56);
        for(int i=0;i<image.Length;i++)
        {
            int x=i%roi.Width+roi.Left,y=i/roi.Width;
            int bg=green ? 0x78923d : 0xffffff;
            if(header.Contains(x,y) && ((end-x)%22<7 || (end-x)%45<4)) bg=green?0xffffff:0x101010;
            if (timer.Contains(x,y))
            {
                int digit=(x-timer.Left+phase)%38;
                int fg=digit>=5 && digit<=11 && y>=25 && y<=63 ? 0xffffff : 0x111823;
                overlay[(y-timer.Top)*timer.Width+x-timer.Left]=fg;
                if (layered) bg=Blend(bg,fg,alpha);
            }
            image[i]=bg;
        }
        return LocalEdges.Analyze(image,roi,timer,alpha,overlay);
    }

    static void BannerCases()
    {
        var screen=new Rectangle(0,0,1920,1080);
        var home=new Rectangle(1576,0,192,88);
        foreach (bool green in new[]{true,false})
        {
            int end=green ? 1656 : 1684;
            foreach (double alpha in new[]{.18,.40,.65})
            foreach (bool layered in new[]{true,false})
            {
                var edges=Banner(home,end,green,alpha,layered,0);
                bool dim;
                var target=edges.Place(home,screen,Avoidance.Move,out dim);
                Check(target.Left>=end+8 && target.Y==0 && screen.Contains(target) && !dim,
                    "title end "+end+" alpha "+alpha+" layered "+layered+" new X="+target.Left);
            }
        }
        var blank=Banner(home,0,true,.40,true,0);
        Check(blank.Clear(home),"timer strokes alone don't cause movement");
        var hit=Banner(home,1656,true,.40,true,0);
        var h=new PlacementHistory();
        h.Start(home,new SlideMarker { Id=100 },false);
        h.Update(home,screen,hit,Avoidance.Move,true,true);
        Check(h.Current==home && !h.Fade,"first hit holds brightness");
        h.Update(home,screen,hit,Avoidance.Move,true,true);
        var safe=h.Current;
        h.Update(home,screen,blank,Avoidance.Move,true,true);
        h.Update(home,screen,blank,Avoidance.Move,false,true);
        Check(h.Current==safe && safe!=home,"one clear sample does not bounce");
        h.Update(home,screen,Banner(safe,1656,true,.40,true,7),Avoidance.Move,true,true);
        Check(h.Current==safe,"new digits after moving keep clear position");
        for (int i=0;i<5;i++) h.Update(home,screen,blank,Avoidance.Move,true,true);
        Check(h.Current==safe,"same slide stays put even after long blank");
        h.Observe(new SlideMarker { Id=101 });
        h.Update(home,screen,blank,Avoidance.Move,true,true);
        h.Update(home,screen,blank,Avoidance.Move,true,true);
        Check(h.Current==home,"return home only on a new slide");
        h.Start(home,new SlideMarker(),false);
        h.Update(home,screen,hit,Avoidance.Fade,true,true);
        h.Update(home,screen,hit,Avoidance.Fade,true,true);
        Check(h.Current==home && h.Fade,"fade only still works on green");
        h.Start(home,new SlideMarker(),false);
        h.Update(home,screen,hit,Avoidance.Off,true,true);
        Check(h.Current==home && !h.Fade,"disabled mode restores home");
        var ruled=new int[96*64];
        for(int i=0;i<ruled.Length;i++) ruled[i]=i%96<50 ? 0x78923d : 0xffffff;
        Check(LocalEdges.Analyze(ruled,new Rectangle(0,0,96,64),Rectangle.Empty,0).Text.Count==0,
            "one straight border isn't a stroke pair");
    }
    static void QuietCases()
    {
        var o=new Options();
        var normal=Face.At(125000,o);
        var basic=Appearance.Select(o,normal,BackgroundKind.Normal,0,false,false);
        Check(basic.Panel==30 && basic.Digits==55,"default split opacity");
        var dark=Appearance.Select(o,normal,BackgroundKind.Dark,0,false,false);
        Check(dark.Panel==10 && dark.Digits==55,"dark slide keeps digits");
        var complex=Appearance.Select(o,normal,BackgroundKind.Complex,0,false,false);
        Check(complex.Panel==15 && complex.Digits==45,"complex slide");
        var blocked=Appearance.Select(o,normal,BackgroundKind.Light,1,false,false);
        var partial=Appearance.Select(o,normal,BackgroundKind.Light,.15,false,false);
        Check(blocked.Panel==5 && blocked.Digits==25 && blocked.DarkInk &&
            partial.Panel>blocked.Panel && partial.Digits>blocked.Digits,"proportional fading on white");
        var hover=Appearance.Select(o,normal,BackgroundKind.Dark,1,true,false);
        Check(hover.Panel==100 && hover.Digits==100,"hover restores full contrast");
        foreach (int ms in new[]{120000,60000,10000,0,-4000})
        {
            var alert=Appearance.Select(o,Face.At(ms,o),BackgroundKind.Dark,1,false,false);
            Check(alert.Digits==100 && alert.Panel==(ms==120000?60:ms==60000?70:85),"alert priority "+ms);
        }
        Check(basic.Equals(Appearance.Select(o,normal,BackgroundKind.Normal,0,false,false)),"no entry animation");
        var home=new Rectangle(0,0,100,60);
        var area=new Rectangle(0,0,260,60);
        var mask=new int[home.Width*home.Height];
        for (int i=0;i<mask.Length;i++) if (i%100%19<6 && i/100>=12 && i/100<48) mask[i]=0xffffff;
        var frame=basic.Compose(mask,100,60,Color.White);
        Check(frame[0]==0 && ((uint)frame[3000]>>24)==140 && ((uint)frame[3010]>>24)==77,"rounded transparent corners and distinct alpha");
        foreach (int gray in new[]{40,130,240})
        {
            var display=new int[frame.Length];
            for (int i=0;i<frame.Length;i++)
            {
                int under=(int)Math.Round(gray*(255-(int)((uint)frame[i]>>24))/255.0);
                display[i]=(frame[i]&0xffffff)+under*65793;
            }
            var scanned=LocalEdges.Analyze(display,home,home,1,frame,true);
            Check(scanned.Clear(home) && scanned.Background.At(home,BackgroundKind.Normal)==
                (gray<80 ? BackgroundKind.Dark : gray>190 ? BackgroundKind.Light : BackgroundKind.Normal),
                "remove own layered digits at brightness "+gray);
        }
        var busy=new int[mask.Length];
        for(int i=0;i<busy.Length;i++) busy[i]=i%2==0 ? 0 : 0xffffff;
        Check(LocalEdges.Analyze(busy,home,Rectangle.Empty,0).Background.At(home,BackgroundKind.Normal)==
            BackgroundKind.Complex,"high variance");
        var map=new SlideMap(area,260,60);
        map.Text.Add(new Rectangle(0,0,172,60));
        map.Text.Add(new Rectangle(0,0,172,60));
        map.Text.Add(new Rectangle(232,0,28,60));
        var h=new PlacementHistory();
        h.Start(home,new SlideMarker{Id=1},false);
        h.Update(home,area,map,Avoidance.Move,true,true);
        h.Update(home,area,map,Avoidance.Move,true,true);
        Check(h.Current.Left>0 && h.Overlap<.8 && h.Fade,"least obstructed position without empty space");
        var duplicated=new SlideMap(area,260,60);
        duplicated.Text.Add(new Rectangle(0,0,40,60));
        duplicated.Text.Add(new Rectangle(20,0,40,60));
        Check(Math.Abs(duplicated.Coverage(home,home,area)-.60)<.001,"overlapping observations counted once");
        var slight=new SlideMap(area,260,60);
        slight.Text.Add(new Rectangle(0,0,252,60));
        h.Start(home,new SlideMarker{Id=1},false);
        h.Update(home,area,slight,Avoidance.Move,true,true);
        h.Update(home,area,slight,Avoidance.Move,true,true);
        Check(h.Current==home && h.Fade,"reject marginal move");
        h.Start(home,new SlideMarker{Id=1},false);
        h.Update(home,area,duplicated,Avoidance.Move,true,true);
        h.Update(home,area,duplicated,Avoidance.Move,true,true);
        Rectangle moved=h.Current;
        var empty=new SlideMap(area,260,60);
        h.Observe(new SlideMarker{Id=2});
        for (int i=1;i<=6;i++) h.Update(home,area,empty,Avoidance.Move,true,false);
        Check(moved!=home && h.Current==moved,"safe spot can remain after slide changes");
        var swap=new SlideMap(area,260,60);
        swap.Text.Add(new Rectangle(100,0,160,60));
        h.Update(home,area,swap,Avoidance.Move,true,true);
        h.Update(home,area,swap,Avoidance.Move,true,true);
        Check(h.Current==home && h.Locked,"new obstruction after flip permits one move");
        h.Update(home,area,duplicated,Avoidance.Move,true,true);
        h.Update(home,area,duplicated,Avoidance.Move,true,true);
        Check(h.Current==home && !h.Fade,"no second move or brightness change");
        o.Opacity=60; o.FadeOpacity=12; o.UpgradeDisplay();
        Check(o.Panel==45 && o.Ink==75 && o.MinPanel==4 && o.MinInk==19,"transfer earlier custom opacity");
    }

    static void StablePageCases()
    {
        var area=new Rectangle(0,0,400,120);
        var home=new Rectangle(0,0,120,60);
        var hit=new SlideMap(area,400,120);
        hit.Text.Add(new Rectangle(0,0,76,120));
        var empty=new SlideMap(area,400,120);
        var dense=new SlideMap(area,400,120);
        dense.Text.Add(area);
        var dark=new BackgroundStats(area);
        var light=new BackgroundStats(area);
        for(int x=0;x<400;x+=4)
        for(int y=0;y<120;y+=4)
        {
            dark.Add(x,y,30);
            light.Add(x,y,240);
        }
        var page=new SlideMarker {Id=301};
        var next=new SlideMarker {Id=302};
        var h=new PlacementHistory();
        h.Start(home,page,false);
        h.Update(home,area,hit,Avoidance.Move,true,true,light);
        Check(!h.Locked && h.Current==home && !h.Fade,"confirmation keeps previous appearance");
        h.Update(home,area,hit,Avoidance.Move,true,true,dark);
        var first=h.Current;
        Check(h.Locked && first!=home && h.Background==BackgroundKind.Dark,"first avoidance commits one position and background");
        var o=new Options();
        var normal=Face.At(125000,o);
        Check(!Face.At(600000,o,600).Pulse && !Face.At(599300,o,600).Pulse &&
            !Face.At(597001,o,600).Pulse,"no initial minute flash on first avoidance");
        Check(Face.At(540000,o,600).Pulse && Face.At(600000,o,601).Pulse,"real minute crossing still highlights");
        var style=Appearance.Select(o,normal,h.Background,h.Overlap,false,false);
        bool stable=true;
        for (int i=0;i<300;i++)
        {
            var sample=new SlideMap(area,400,120);
            if (i%2==0) sample.Text.Add(first);
            if (i%3==0) sample.Text.Add(area);
            stable &= !h.Observe(i%5==0 ? new SlideMarker() : page);
            h.Update(home,area,i%7==0 ? null : sample,Avoidance.Move,true,true,i%2==0 ? dark : light);
            stable &= h.Current==first && h.Locked &&
                Appearance.Select(o,normal,h.Background,h.Overlap,false,false).Equals(style);
        }
        Check(stable,"300 same-slide samples, changing backgrounds, cache replacement and missing COM");
        Check(h.Observe(next) && !h.Locked && h.Current==first,"slide change rearms without jumping home");
        h.Update(home,area,empty,Avoidance.Move,true,true,light);
        h.Update(home,area,empty,Avoidance.Move,true,true,light);
        Check(h.Current==home && h.Locked,"new page returns only once");
        for(int i=0;i<10;i++) h.Update(home,area,hit,Avoidance.Move,true,true,dark);
        Check(h.Current==home && h.Background==BackgroundKind.Light,"animation after return cannot move again");
        Check(h.Observe(page),"revisiting earlier slide rearms");
        h.Update(home,area,hit,Avoidance.Move,true,true,dark);
        h.Update(home,area,hit,Avoidance.Move,true,true,dark);
        Check(h.Locked && h.Current==first,"revisited page avoids again");
        h.Rearm();
        Check(!h.Locked && h.Current==first,"manual recheck never jumps through home");
        h.Update(home,area,dense,Avoidance.Move,true,true,light);
        h.Update(home,area,dense,Avoidance.Move,true,true,light);
        h.Update(home,area,empty,Avoidance.Move,true,true,dark);
        Check(h.Locked && h.Current==first && h.Fade && h.Background==BackgroundKind.Light,"no space fixes dim level");
        h.Start(home,page,true);
        h.Update(home,area,hit,Avoidance.Move,true,true,dark);
        h.Update(home,area,hit,Avoidance.Move,true,true,dark);
        Check(h.Locked && h.Current==home && h.Observe(next),"manual drag pins until next slide");
        h.Start(home,new SlideMarker(),false);
        h.Update(home,area,hit,Avoidance.Move,true,true,dark);
        h.Update(home,area,hit,Avoidance.Move,true,true,dark);
        Check(!h.Observe(page) && h.Locked,"late page identification does not unlock");
        Check(!h.Observe(new SlideMarker{Position=5}) && !h.Observe(page) && h.Locked,"intermittent ID fallback does not unlock");
        h.Start(home,new SlideMarker{Position=5},true);
        Check(h.Observe(new SlideMarker{Position=6}),"show position fallback detects navigation");
        using (var probe=new Probe())
        {
            object slide;
            var known=probe.ReadPage(new {View=new { Slide=new { SlideID=9 }, CurrentShowPosition=8 }},out slide);
            Check(known.Id==9 && known.Position==8 && slide!=null,"extract slide ID independently of geometry");
            var alt=probe.ReadPage(new {View=new { CurrentShowPosition=8 }},out slide);
            Check(alt.Position==8 && alt.Id==0 && slide==null,"protected position without a slide object");
        }
    }
    static void CurrentAnchorCases()
    {
        var opt=new Options();
        Check(!opt.ReturnHome && opt.MoveGapSeconds==1,"quiet move defaults");
        var screen=new Rectangle(0,0,1920,1080);
        var home=new Rectangle(1576,0,192,88);
        var current=new Rectangle(1301,0,192,88);
        var page=new SlideMarker {Id=101,Position=1};
        var missing=new SlideMarker();
        var blank=new SlideMap(screen,1920,1080);
        var hit=new SlideMap(screen,1920,1080);
        hit.Add(1370,44,518,33);
        // Same geometry with a bitmap header and simulated per-pixel timer.
        var roi=new Rectangle(810,0,1110,320);
        var pixels=new int[roi.Width*roi.Height];
        var mask=new int[current.Width*current.Height];
        for (int i=0;i<mask.Length;i++)
            if (i%current.Width%22<6 && i/current.Width>=25 && i/current.Width<65) mask[i]=0xffffff;
        var overlay=new Appearance(15,45).Compose(mask,current.Width,current.Height,Color.White);
        for (int i=0;i<pixels.Length;i++)
        {
            int x=roi.Left+i%roi.Width, y=i/roi.Width;
            int bg=x>=1370 && x<1888 && y>=44 && y<77 && x%13<4 ? 0 : 255;
            if (!current.Contains(x,y)) pixels[i]=bg*65793;
            else
            {
                int fg=overlay[y*current.Width+x-current.Left];
                pixels[i]=(fg&0xffffff)+(int)(bg*(255-((uint)fg>>24))/255)*65793;
            }
        }
        var image=LocalEdges.Analyze(pixels,roi,current,1,overlay,true);
        bool partial;
        var location=image.Place(current,screen,Avoidance.Move,out partial);
        Check(!partial && !image.Clear(current) && hit.Clear(location) && image.Clear(location),
            "bitmap-only right-hand title behind layered timer");
        var h=new PlacementHistory();
        h.Start(current,page,false);
        for (int i=0;i<2;i++) h.Update(home,screen,hit,Avoidance.Move,true,false);
        var landing=h.Current;
        Check(landing!=current && hit.Clear(landing) && screen.Contains(landing),
            "1920x1080 conference header clears at "+landing);
        Check(!h.WantsScan(page,1000) && !h.WantsScan(missing,1300) && !h.WantsScan(missing,3500),
            "short COM interruption cannot move a known slide");
        Check(!h.WantsScan(page,3600) && !h.WantsScan(missing,3900) && !h.WantsScan(missing,6100),
            "page ID recovery resets timeout");
        Check(h.Observe(new SlideMarker{Position=2}),"fall back to show position after losing slide ID");
        for(int i=0;i<20;i++) h.Update(home,screen,blank,Avoidance.Move,true,false);
        Check(h.Current==landing,"next blank page stays at new anchor");
        var obstruction=new SlideMap(screen,1920,1080);
        obstruction.Text.Add(new Rectangle(landing.Left,landing.Top,26,25));
        for(int i=0;i<2;i++) h.Update(home,screen,obstruction,Avoidance.Move,true,false);
        Check(h.Current!=home && h.Current!=landing && obstruction.Clear(h.Current) &&
            Math.Abs(h.Current.Left-landing.Left)<60,"new obstruction searches from landing, not saved home");
        var late=new SlideMap(screen,1920,1080);
        late.Text.Add(h.Current);
        h.VerifyLanding(screen,late,null);
        Check(h.Locked && late.Clear(h.Current),"delayed header rechecked invisibly");
        h.Start(current,missing,false);
        h.WantsScan(missing,0);
        for(int i=0;i<2;i++) h.Update(home,screen,hit,Avoidance.Move,true,false);
        Check(h.Locked && h.Current==landing && h.WantsScan(missing,3000),"no ID continues local sampling");
        for(int i=0;i<30;i++) h.Review(screen,i%3==0 ? blank : obstruction,Avoidance.Move,null);
        Check(h.Current==landing,"intermittent video does not relocate");
        h.Review(screen,null,Avoidance.Move,null);
        for(int i=0;i<2;i++) h.Review(screen,obstruction,Avoidance.Move,null);
        Check(h.Current==landing,"wait for three matching clear destinations");
        h.Review(screen,obstruction,Avoidance.Move,null);
        Check(h.Current!=landing && obstruction.Clear(h.Current),"persistent new collision without page ID");
        var dense=new SlideMap(screen,1920,1080);
        dense.Text.Add(screen);
        for(int i=0;i<3;i++) h.Review(screen,dense,Avoidance.Move,null);
        var still=h.Current;
        Check(h.Fade && h.Locked,"no safe space dims in place");
        for(int i=0;i<3;i++) h.Review(screen,blank,Avoidance.Move,null);
        Check(h.Current==still && !h.Fade && !h.Locked,"stable clear samples remove dimming");
        h.Start(current,missing,true);
        h.WantsScan(missing,0);
        Check(!h.WantsScan(missing,30000),"manual placement remains pinned without page ID");
        h.Start(current,page,false);
        for(int i=0;i<2;i++) h.Update(home,screen,dense,Avoidance.Move,true,false);
        Check(h.Fade && h.WantsScan(page,0),"no-space decision still allows first move");
        for(int i=0;i<3;i++) h.Review(screen,hit,Avoidance.Move,null);
        Check(h.Current==landing && !h.WantsScan(page,3500),"a clear alternative appears later on same slide");
    }

    static void TransitionCases()
    {
        var old=new Rectangle(100,0,192,88);
        var dest=new Rectangle(100,100,192,88);
        var before=new Appearance(15,45);
        var after=new Appearance(30,55);
        var move=new MoveTransition();
        foreach(int gap in new[]{1,2})
        {
            move.Begin(100,gap,old,before,18);
            int show=320+gap*1000;
            bool stable=true;
            int checks=0;
            byte prev=255;
            for(int ms=0;ms<=show+520;ms+=10)
            {
                var target=dest;
                var style=after;
                int classic=40;
                byte alpha=move.Frame(100+ms,false,ref target,ref style,ref classic);
                if (move.CheckGap(100+ms)) checks++;
                if(ms<320) stable &= target==old && style.Equals(before) && classic==18 && alpha<=prev;
                else stable &= target==dest && style.Equals(after) && classic==40 &&
                    (ms<=show ? alpha==0 : alpha>=prev);
                prev=alpha;
            }
            Check(stable && prev==255 && !move.Active && checks==1,
                "monotone fade, zero alpha during "+gap+"s gap, one recheck");
        }
        foreach(var gap in new[]{0,1})
        {
            move.Begin(0,gap,old,before,18);
            var target=dest;
            var style=after;
            int classic=40;
            byte alpha=move.Frame(600,gap==1,ref target,ref style,ref classic);
            Check(!move.Active && alpha==255 && target==dest && style.Equals(after),
                gap==0 ? "direct move option" : "warning interrupts invisible interval");
        }
    }

    static void Main()
    {
        CurrentAnchorCases();
        TransitionCases();
        StablePageCases();
        QuietCases();
        BannerCases();
        ProtectedCases();
        HeaderCases();
        NewCases();
        foreach (bool pause in new[] { false, true })
        {
            var b = new Book();
            b.Settings.PauseAway=pause;
            b.Observe(0,A,Empty,"");
            Check(b.Focus==A && b.Current==null,"standby");
            b.Observe(0,A,Show,"");
            Talk t=b.Current;
            Check(t.InShow && t.Remaining(0)==600000,"F5");
            for (int i=1;i<=180;i++) b.Observe(i*1000,B,Show,B);
            Check(b.Talks.Count==1 && b.Current==t && t.Remaining(180000)==420000,"slides and foreground change");
            b.Observe(180000,A,Empty,"");
            b.Observe(190000,A,Show,"");
            Check(t.Remaining(190000)==(pause?420000:410000),"10s gap pause="+pause);
            t.SetPaused(200000,true,false);
            b.Observe(205000,"",Empty,"");
            b.Observe(209000,"",Show,"");
            Check(t.Paused && t.Remaining(209000)==t.Remaining(200000),"manual pause survives reentry");
            t.SetPaused(210000,false,false);
            b.Observe(220000,B,new[]{B},"");
            Check(b.Current!=t && b.Current.Remaining(220000)==600000,"same name different folder");
            b.Observe(221000,B,new[]{A,B},A);
            Check(b.Current==t && b.Talks.Count==2,"simultaneous shows");
            b.Observe(230000,A,Empty,"");
            b.Observe(350000,A,Show,"");
            Check(!t.Pending,"exactly 120s");
            b.Observe(351000,A,Empty,"");
            b.Observe(471001,A,Show,"");
            Check(t.Pending && !t.Alert(9999999),"expired no auto reset or chime");
            b.Resolve(472000);
            Check(!t.Pending && !t.AutoPaused && t.Remaining(472000)<410000,"explicit recovery");
            b.End();
            b.Observe(473000,A,Show,"");
            Check(b.Current.Ended,"end latch");
            b.Observe(474000,A,Empty,"");
            b.Observe(475000,A,Show,"");
            Check(b.Current.Remaining(475000)==600000,"new round");
            b.Settings.Limit=0;
            b.Observe(476000,A,Empty,"");
            b.Observe(999999,A,Show,"");
            Check(!b.Current.Pending,"unlimited recovery");
        }
        var manual=new Book();
        manual.Begin(A,1000000,false);
        manual.Observe(1001000,A,Show,A);
        Check(!manual.Current.Pending && manual.Current.Remaining(1001000)==599000,"manual start before F5");
        manual.Settings.Auto=false;
        manual.Observe(1002000,B,new[]{B},B);
        Check(manual.Current.Key==A && manual.Find(B)==null,"automatic detection disabled");
        var o=new Options();
        string[] dual={"laptop","projector"};
        Check(Output.Select(o,dual,"laptop","projector",true)[0]=="projector","show screen");
        o.Target=Target.Speaker;
        Check(Output.Select(o,dual,"laptop","projector",true)[0]=="laptop" &&
            Output.Select(o,dual,"laptop","laptop",true)[0]=="projector","speaker both layouts");
        Check(Output.Select(o,new[]{"laptop"},"laptop","laptop",true).Length==0 &&
            Output.Select(o,dual,"laptop","",true).Length==0,"speaker privacy fallback");
        o.Target=Target.Both;
        Check(Output.Select(o,dual,"laptop","projector",true).Length==2 &&
            Output.Select(o,new[]{"laptop"},"laptop","",true).Length==1,"dual unplug");
        o.Target=Target.Device;
        o.Device="projector";
        Check(Output.Select(o,dual,"laptop","laptop",true)[0]=="projector" &&
            Output.Select(o,new[]{"laptop"},"laptop","",true)[0]=="laptop","device unplug");
        Check(Face.At(543000,o).Alpha==40 && Face.At(540000,o).Alpha==100 &&
            Face.At(537001,o).Alpha==100 && Face.At(537000,o).Alpha==40,"minute pulse edges");
        Check(Face.At(60000,o).Tone==Tone.Warning && Face.At(10000,o).Tone==Tone.Critical,"thresholds");
        Check(Face.At(1,o).Digits=="00:01" && Face.At(0,o).Tone==Tone.Due &&
            Face.At(-23000,o).Digits=="+00:23","zero and overtime");
        o.HoldZero=true;
        Check(Face.At(-9999999,o).Digits=="00:00","hold zero");
        var x=new Book();
        x.Begin(A,1000,true);
        Check(!x.Current.Alert(600999) && x.Current.Alert(601000) && !x.Current.Alert(602000),"single alert");
        x.Begin(A,5000,true);
        x.Settings.Opacity=66;
        x.Settings.ReturnHome=true;
        x.Settings.MoveGapSeconds=2;
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
        var storage=new Storage(path);
        storage.Write(x,15000);
        storage.Write(x,16000);
        var saved=storage.Read();
        Check(saved.Settings.ReturnHome && saved.Settings.MoveGapSeconds==2,"custom move settings persist");
        string profile=Path.Combine(path,"timer.xml");
        File.WriteAllText(profile,File.ReadAllText(profile).Replace("<MoveGapSeconds>2</MoveGapSeconds>","")
            .Replace("<ReturnToStart>true</ReturnToStart>",
            "<SoftArrival>true</SoftArrival><ReturnHome>true</ReturnHome>"));
        Book restored=storage.Read();
        Check(!restored.Settings.ReturnHome && restored.Settings.MoveGapSeconds==1 && restored.SavedAt==16000 && restored.Current.Key==A,
            "1.3.0 profile ignores obsolete animation but retains preferences and session");
        restored.Recover(25000,Show);
        Check(restored.Current.Remaining(25000)==580000 && restored.Settings.Opacity==66,"restart during show");
        restored.Settings.PauseAway=true;
        restored.Recover(25000,Empty);
        restored.Observe(26000,A,Show,A);
        Check(restored.Current.Remaining(26000)==589000,"exit during outage");
        File.WriteAllText(Path.Combine(path,"timer.xml"),"<");
        Check(storage.Read().SavedAt==15000,"corrupt checkpoint fallback");
        Directory.Delete(path,true);
        var sw=Stopwatch.StartNew();
        long before=GC.GetTotalMemory(true);
        for (long i=5000;i<=86405000;i+=100)
        {
            if (i%600==0) x.Observe(i,A,Show,A);
            Face.At(x.Current.Remaining(i),o);
        }
        Check(x.Current.Remaining(86405000)==-85800000 && x.Talks.Count==1,"24h simulated 10Hz");
        Console.WriteLine("Simulation ms={0}, retained heap delta={1}",sw.ElapsedMilliseconds,GC.GetTotalMemory(true)-before);
        sw.Restart();
        long start=DateTime.UtcNow.Ticks;
        x.Begin(A,0,true);
        Thread.Sleep(3100);
        long drift=Math.Abs(600000-x.Current.Remaining(sw.ElapsedMilliseconds)-(DateTime.UtcNow.Ticks-start)/10000);
        Console.WriteLine("Elapsed vs UTC delta ms={0}",drift);
        Check(drift<50,"blocked UI catch-up");
        Console.WriteLine("{0} checks passed",passed);
    }
}
