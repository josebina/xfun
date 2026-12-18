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
    static void Main()
    {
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
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
        var storage=new Storage(path);
        storage.Write(x,15000);
        storage.Write(x,16000);
        Book restored=storage.Read();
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
