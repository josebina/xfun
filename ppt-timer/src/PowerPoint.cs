using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;

namespace TalkTimer
{
    // One short-lived COM graph per sample. Never create an Office instance or activate a window.
    internal sealed class Probe : IDisposable
    {
        internal static volatile string Error="";
        internal static volatile bool ReadText = true;
        // This cache is confined to the Office STA. It holds geometry only.
        static SlideMap cached;
        static string cacheKey;
        static long cachedAt;
        static readonly Stopwatch clock=Stopwatch.StartNew();
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out object obj);
        readonly Stack<object> refs = new Stack<object>();
        object Track(object value)
        {
            if (value != null && Marshal.IsComObject(value)) refs.Push(value);
            return value;
        }
        object Get(object obj, string name, params object[] args)
        {
            var flags=BindingFlags.Public | BindingFlags.Instance | BindingFlags.GetProperty;
            try { return Track(obj.GetType().InvokeMember(name,flags,null,obj,args)); }
            catch (Exception) {
                if (args.Length==0) throw;
                return Track(obj.GetType().InvokeMember(name,BindingFlags.Public | BindingFlags.Instance |
                    BindingFlags.InvokeMethod,null,obj,args));
            }
        }
        object Try(object obj, string name)
        {
            try { return Get(obj, name); } catch (Exception) { return null; }
        }
        object App()
        {
            try { return Track(Marshal.GetActiveObject("PowerPoint.Application")); }
            catch (Exception)
            {
                // Office can register late in the ROT. Modern versions nest paneClassDC.
                object app=null;
                foreach (var w in Windows.Read())
                {
                    if (w.Show) continue;
                    Windows.EnumChildWindows(new IntPtr(w.Handle),delegate(IntPtr pane,IntPtr data) {
                        if (!Windows.Class(pane).Equals("paneClassDC",StringComparison.OrdinalIgnoreCase)) return true;
                        object window;
                        Guid dispatch = new Guid("00020400-0000-0000-C000-000000000046");
                        if (AccessibleObjectFromWindow(pane,0xfffffff0,ref dispatch,out window)==0 && window!=null)
                            app=Try(Track(window),"Application");
                        return app==null;
                    },IntPtr.Zero);
                    if (app!=null) return app;
                }
                throw;
            }
        }

        double Number(object obj,string name) { return Convert.ToDouble(Get(obj,name)); }
        internal void Shape(SlideMap map,object shape)
        {
            if (Number(shape,"Visible")==0) return;
            int type=(int)Number(shape,"Type");
            // Groups, SmartArt, charts and tables can contain text outside a standard TextFrame.
            if (type!=6 && type!=24 && type!=3 && type!=19 &&
                Convert.ToInt32(Try(shape,"HasTable"))==0 && Convert.ToInt32(Try(shape,"HasChart"))==0)
            {
                if (Number(shape,"HasTextFrame")==0) return;
                object frame=Get(shape,"TextFrame");
                if (Number(frame,"HasText")==0) return;
                object range=Try(frame,"TextRange");
                if (range!=null && Number(shape,"Rotation")==0)
                {
                    try {
                        double width=Number(range,"BoundWidth"), height=Number(range,"BoundHeight");
                        if (width>0 && height>0)
                        {
                            map.Add(Number(range,"BoundLeft"),Number(range,"BoundTop"),width,height);
                            return;
                        }
                    } catch (Exception) { /* Fall back to the entire shape. */ }
                }
            }
            map.Add(Number(shape,"Left"),Number(shape,"Top"),Number(shape,"Width"),Number(shape,"Height"));
        }
        SlideMap Layout(string key,object deck,object slide,int slideId,IntPtr hwnd)
        {
            Rectangle view=Windows.View(hwnd);
            if (view.Width<80 || view.Height<40) return null;
            string id=key+"|"+slideId+"|"+hwnd;
            if (slideId>0 && cached!=null && cacheKey==id && view==cached.View && clock.ElapsedMilliseconds-cachedAt<12000)
                return cached;
            object setup=Get(deck,"PageSetup");
            var map=new SlideMap(view,Number(setup,"SlideWidth"),Number(setup,"SlideHeight"));
            long start=clock.ElapsedMilliseconds;
            ReadLayer(map,slide,false,start);
            var layout=Try(slide,"CustomLayout");
            ReadLayer(map,layout,true,start);
            if (Convert.ToString(Try(slide,"DisplayMasterShapes"))!="0" &&
                (layout==null || Convert.ToString(Try(layout,"DisplayMasterShapes"))!="0"))
                ReadLayer(map,Try(slide,"Master"),true,start);
            cacheKey=id; cachedAt=clock.ElapsedMilliseconds;
            return cached=map;
        }
        internal void ReadLayer(SlideMap map, object layer, bool inherited, long start)
        {
            if (layer==null) return;
            object shapes=Try(layer,"Shapes");
            if (shapes==null) return;
            int count=Convert.ToInt32(Try(shapes,"Count"));
            for (int i=1;i<=count;i++)
            {
                // Retain already measured text even when a complex page exceeds the budget.
                if ((start>=0 && clock.ElapsedMilliseconds-start>850) || i>200) break;
                try {
                    var shape=Get(shapes,"Item",i);
                    // Master placeholder prompts are not displayed on the slide.
                    if (inherited && Number(shape,"Type")==14) continue;
                    Shape(map,shape);
                }
                catch (Exception ex) { Debug.WriteLine(ex); }
            }
        }
        string Key(object deck)
        {
            string name = Convert.ToString(Get(deck, "FullName"));
            if (String.IsNullOrEmpty(name)) throw new InvalidOperationException();
            return name;
        }
        Snapshot Read()
        {
            var s = new Snapshot();
            var processes = Process.GetProcessesByName("POWERPNT");
            foreach (var p in processes) p.Dispose();
            if (processes.Length == 0) return s;
            object app = App();
            object windows = Try(app, "SlideShowWindows");
            int count = windows==null ? 0 : Convert.ToInt32(Try(windows, "Count"));
            IntPtr front = Windows.GetForegroundWindow();
            object protectedView=Try(app,"ActiveProtectedViewWindow");
            s.ProtectedActive=protectedView!=null;
            object protectedDeck=protectedView==null ? null : Try(protectedView,"Presentation");
            if (count==0)
            {
                // Protected decks can be absent from both Presentations and SlideShowWindows.
                // Only query existing read-only objects. Never invoke Edit, Open or Run.
                object collection=Try(app,"ProtectedViewWindows");
                int n=collection==null ? 0 : Convert.ToInt32(Try(collection,"Count"));
                for (int i=0;i<=n;i++)
                {
                    try {
                        object deck=i==0 ? protectedDeck : Try(Get(collection,"Item",i),"Presentation");
                        if (deck==null) continue;
                        object win=Try(deck,"SlideShowWindow");
                        if (win==null) continue;
                        Register(s,deck,win,front,true);
                        s.Source="受保护视图 · Office";
                        break;
                    }
                    catch (Exception ex) { Debug.WriteLine(ex); }
                }
            }
            if (s.Shows.Count+count==0 || !ReadText) cached=null;
            for (int i = 1; i <= count; i++)
            {
                object win = Get(windows, "Item", i);
                Register(s,Get(win,"Presentation"),win,front,count==1);
            }
            if (s.Shows.Count!=1)
            {
                object deck = protectedDeck ?? Try(app, "ActivePresentation");
                if (deck == null) {
                    var decks=Try(app,"Presentations");
                    if (decks!=null && Number(decks,"Count")==1) deck=Get(decks,"Item",1);
                }
                if (deck != null) s.Editor = Key(deck);
                if (s.Preferred == "") s.Preferred = s.Editor;
            }
            return s;
        }

        internal SlideMarker ReadPage(object win,out object slide)
        {
            object view=Try(win,"View");
            slide=view==null ? null : Try(view,"Slide");
            int id=slide==null ? 0 : Convert.ToInt32(Try(slide,"SlideID"));
            int position=view==null || id>0 ? 0 : Convert.ToInt32(Try(view,"CurrentShowPosition"));
            return new SlideMarker { Id=id,Position=position };
        }

        void Register(Snapshot s,object deck,object win,IntPtr front,bool single)
        {
            string key = Key(deck);
            s.Shows.Add(key);
            object slide=null;
            if (ReadText)
            {
                try { s.Pages[key]=ReadPage(win,out slide); }
                catch (Exception ex) { Debug.WriteLine(ex); }
            }
            IntPtr hwnd = new IntPtr(Convert.ToInt32(Try(win, "HWND")));
            if (!IsWindow(hwnd) && single)
                hwnd = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "screenClass", null);
            if (IsWindow(hwnd))
            {
                if (hwnd == front) s.Preferred = key;
                s.Handles[key]=hwnd.ToInt64();
                if (slide!=null && s.Pages.ContainsKey(key) && (single || hwnd==front || s.Shows.Count==1))
                {
                    try { s.Maps[key]=Layout(key,deck,slide,s.Pages[key].Id,hwnd); }
                    catch (Exception ex) { Debug.WriteLine(ex); }
                }
                s.Devices[key] = Screen.FromHandle(hwnd).DeviceName;
            }
            else
            {
                object left = Try(win, "Left"), top = Try(win, "Top");
                if (left != null && top != null)
                    s.Devices[key] = Screen.FromPoint(new Point((int)(Convert.ToDouble(left)*4/3)+5,
                        (int)(Convert.ToDouble(top)*4/3)+5)).DeviceName;
            }
        }
        public void Dispose()
        {
            while (refs.Count != 0)
            {
                try { Marshal.ReleaseComObject(refs.Pop()); }
                catch (InvalidComObjectException) { }
            }
        }

        public static void Start(Action<Snapshot> update, Func<bool> enabled)
        {
            var worker = new Thread(delegate() {
                while (true)
                {
                    if (enabled())
                    {
                        Snapshot s = null;
                        try { using (var probe = new Probe()) s = probe.Read(); Error=""; }
                        catch (Exception ex) { Error=" (0x"+ex.GetBaseException().HResult.ToString("X8")+")"; }
                        update(s);
                    }
                    Thread.Sleep(450);
                }
            });
            worker.SetApartmentState(ApartmentState.STA);
            worker.IsBackground = true;
            worker.Start();
        }
    }
}
