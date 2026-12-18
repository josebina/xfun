using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyProduct("演讲计时器")]
[assembly: System.Reflection.AssemblyDescription("PowerPoint 演讲计时器")]

namespace TalkTimer
{
    internal sealed class Program : ApplicationContext
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetProcessDpiAwarenessContext(IntPtr context);

        [STAThread]
        static void Main()
        {
            bool first;
            using (var singleton = new Mutex(true, @"Local\Xfun.TalkTimer.v1", out first))
            {
                if (!first) return;
                SetProcessDpiAwarenessContext(new IntPtr(-4));
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var app = new Program()) Application.Run(app);
            }
        }

        readonly Storage store = new Storage(Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),"Xfun","TalkTimer"));
        readonly long epoch = DateTime.UtcNow.Ticks / 10000;
        readonly Stopwatch clock = Stopwatch.StartNew();
        long Now { get { return epoch + clock.ElapsedMilliseconds; } }
        readonly Book book;
        Options Opt { get { return book.Settings; } }
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly Overlay[] views = new Overlay[2];
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval=100 };
        volatile bool auto;
        volatile Snapshot latest;
        volatile bool sampled;
        Snapshot state = new Snapshot();
        bool recovering = true, busy, editing, writeError;
        long nextSave, nextRaise, checkpoint;
        Screen[] screens = Screen.AllScreens;
        string showDevice = "";
        ToolStripItem heading, start, pause, stop, hide, settings;

        Program()
        {
            book = store.Read();
            checkpoint = book.SavedAt;
            auto = Opt.Auto;
            heading = menu.Items.Add("演讲计时器");
            heading.Enabled = false;
            menu.Items.Add(new ToolStripSeparator());
            start = menu.Items.Add("开始",null,delegate { Begin(); });
            pause = menu.Items.Add("暂停",null,delegate {
                Talk t = book.Current;
                if (t == null || t.Ended) return;
                if (t.Pending) book.Resolve(Now);
                else t.SetPaused(Now,!(t.Paused || t.AutoPaused),false);
                Save();
            });
            stop = menu.Items.Add("结束本轮",null,delegate { book.End(); Save(); });
            menu.Items.Add(new ToolStripSeparator());
            hide = menu.Items.Add("隐藏",null,delegate { Opt.Hidden = !Opt.Hidden; Save(); });
            settings = menu.Items.Add("设置…",null,delegate { Edit(); });
            menu.Items.Add("退出程序（保留进度）",null,delegate { ExitThread(); });
            menu.Opening += delegate {
                Talk t = book.Current;
                bool running = t != null && !t.Ended;
                heading.Text = (book.Focus == "" || book.Focus == Book.Manual ? "手动计时" :
                    book.Focus.Split('\\','/').Last().Replace("&","&&"));
                if (heading.Text.Length > 36) heading.Text = heading.Text.Substring(0,33)+"…";
                start.Text = running ? "重置并开始新一轮" : "开始计时";
                pause.Visible = stop.Visible = running;
                if (running) pause.Text = t.Pending ? "恢复上一轮" : t.Paused || t.AutoPaused ? "继续" : "暂停";
                hide.Text = Opt.Hidden ? "显示悬浮窗" : "隐藏悬浮窗";
                settings.Enabled = !editing;
            };
            for (int i=0;i<views.Length;i++)
            {
                var v = views[i] = new Overlay(menu);
                v.Moved += (x,y)=>{ Opt.X=x; Opt.Y=y; Save(); };
                v.Zoom += d=>{
                    int w = Math.Max(128,Math.Min(800,Opt.Width+d*16));
                    Opt.Font = Math.Max(16,Math.Min(300,(int)Math.Round(Opt.Font*w/(double)Opt.Width)));
                    Opt.Width=w; Save();
                };
                v.DoubleClick += delegate { Edit(); };
            }
            tray.ContextMenuStrip=menu;
            tray.Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
            tray.DoubleClick += delegate { Edit(); };
            tray.Text="演讲计时器 · 双击设置";
            tray.Visible=true;
            Probe.Start(s=>{ latest=s; sampled=true; },()=>auto);
            timer.Tick += delegate { Tick(); };
            timer.Start();
        }

        void Begin()
        {
            string key = book.Focus=="" ? Book.Manual : book.Focus;
            book.Begin(key,Now,state.Shows.Contains(key,StringComparer.OrdinalIgnoreCase));
            Opt.Hidden=false;
            Save();
        }

        void Edit()
        {
            if (editing) return;
            editing=true;
            using (var dialog = new Preferences(Opt,book.Current!=null && !book.Current.Ended))
            {
                string original = book.Focus;
                if (dialog.ShowDialog()==DialogResult.OK)
                {
                    Options o=dialog.Value;
                    if (o.Login!=Opt.Login)
                    {
                        try
                        {
                            using (var run=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                            {
                                if (o.Login) run.SetValue("XfunTalkTimer","\""+Application.ExecutablePath+"\"");
                                else run.DeleteValue("XfunTalkTimer",false);
                            }
                        }
                        catch (Exception) { o.Login=Opt.Login; tray.ShowBalloonTip(3000,"演讲计时器","无法更改登录启动项",ToolTipIcon.Warning); }
                    }
                    book.Settings=o;
                    if (auto!=o.Auto)
                    {
                        auto=o.Auto; busy=false;
                        state=new Snapshot();
                        latest=null; sampled=false;
                        if (!auto)
                        {
                            book.Talks.RemoveAll(t=>t.Key!=Book.Manual);
                            book.Focus=book.Find(Book.Manual)==null ? "" : Book.Manual;
                            showDevice="";
                        }
                    }
                    if (dialog.Restart && book.Focus==original && book.Current!=null) Begin();
                    Save();
                }
            }
            editing=false;
        }

        void Save()
        {
            try
            {
                store.Write(book,recovering ? checkpoint : Now);
                writeError=false;
            }
            catch (Exception ex) { Debug.WriteLine(ex); writeError=true; }
            nextSave=Now+10000;
        }

        void Tick()
        {
            long now=Now;
            if (!menu.Visible && auto && sampled)
            {
                Snapshot s=latest;
                busy=s==null;
                if (s!=null && s!=state)
                {
                    bool changed = recovering || !s.Shows.SequenceEqual(state.Shows);
                    if (recovering) { book.Recover(now,s.Shows); recovering=false; }
                    string previous=book.Focus;
                    state=s;
                    book.Observe(now,s.Editor,s.Shows,s.Preferred);
                    if (!state.Devices.TryGetValue(book.Focus,out showDevice)) showDevice="";
                    if (changed || previous!=book.Focus) Save();
                }
            }
            if (!auto) recovering=false;
            Talk t=book.Current;
            bool active=t!=null && !t.Ended;
            bool standby=auto && !active && book.Focus!=Book.Manual && book.Focus!="" && Opt.Standby && t==null;
            if (active && (!recovering || t.Key==Book.Manual) && t.Alert(now))
            {
                Save();
                if (Opt.Chime) System.Media.SystemSounds.Asterisk.Play();
            }
            if (now>=nextSave && book.Talks.Any(x=>x.InShow) && !recovering && !busy) Save();
            bool raise=now>=nextRaise;
            if (raise)
            {
                screens=Screen.AllScreens;
                nextRaise=now+1200;
            }
            if (screens.Length==0) return;
            var primary=screens.FirstOrDefault(x=>x.Primary) ?? screens.First();
            string[] outputs=Output.Select(Opt,screens.Select(x=>x.DeviceName).ToArray(),
                primary.DeviceName,showDevice,state.Shows.Count>0);
            bool privacy=outputs.Length==0;
            bool visible=(active || standby) && !Opt.Hidden && !privacy;
            int interval=visible ? 100 : 300;
            if (timer.Interval!=interval) timer.Interval=interval;
            string tip="演讲计时器 · "+(writeError ? "保存失败" : privacy ? "未确认独立演讲屏，已隐藏" :
                auto && busy ? "等待 PowerPoint 响应" : Opt.Hidden ? "已隐藏" : active ? "本轮计时" :
                auto ? "自动识别" : "手动模式");
            if (tray.Text!=tip) tray.Text=tip;
            Face face=Face.At(active ? t.Remaining(now) : Opt.Duration*1000L,Opt);
            string label=standby ? "待命 · 双击设置" : !active ? "" : t.Pending ? "右键选择续计或重置" :
                t.Paused || t.AutoPaused ? "已暂停" : face.Tone==Tone.Due ? "时间到" :
                face.Tone==Tone.Over ? "超时" : "";
            if (standby) face.Alpha=80;
            else if (label!="") face.Alpha=100;
            for (int i=0;i<views.Length;i++)
            {
                Screen screen=i>=outputs.Length ? null : screens.FirstOrDefault(x=>x.DeviceName==outputs[i]);
                Overlay v=views[i];
                if (!visible || screen==null) { if (v.Visible) v.Hide(); continue; }
                v.Display(screen.WorkingArea,Opt,face,label);
                if (raise && !editing && !menu.Visible) v.Raise();
            }
        }

        protected override void ExitThreadCore()
        {
            timer.Stop();
            Save();
            tray.Visible=false;
            tray.Dispose();
            foreach (var v in views) v.Dispose();
            menu.Dispose();
            timer.Dispose();
            base.ExitThreadCore();
        }
    }
}
