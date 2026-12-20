using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace TalkTimer
{
    internal static class Windows
    {
        internal delegate bool Visit(IntPtr hwnd,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(Visit visit,IntPtr data);
        [DllImport("user32.dll")] internal static extern bool EnumChildWindows(IntPtr parent,Visit visit,IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder name,int length);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int length);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out Rect rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref Point point);
        struct Rect { public int Left,Top,Right,Bottom; }

        internal static Rectangle View(IntPtr hwnd)
        {
            Rect r;
            Point origin=Point.Empty;
            if (!GetClientRect(hwnd,out r) || !ClientToScreen(hwnd,ref origin)) return Rectangle.Empty;
            return new Rectangle(origin.X,origin.Y,r.Right,r.Bottom);
        }
        internal static string Class(IntPtr hwnd)
        {
            var text=new StringBuilder(128);
            GetClassName(hwnd,text,text.Capacity);
            return text.ToString();
        }
        static string Caption(IntPtr hwnd)
        {
            var text=new StringBuilder(1024);
            GetWindowText(hwnd,text,text.Capacity);
            return text.ToString().Trim();
        }

        internal static bool Full(Rectangle view,Rectangle screen)
        {
            return Math.Abs(view.Left-screen.Left)<=3 && Math.Abs(view.Top-screen.Top)<=3 &&
                Math.Abs(view.Right-screen.Right)<=3 && Math.Abs(view.Bottom-screen.Bottom)<=3;
        }
        internal static bool SlideClass(string cls)
        {
            return cls=="screenclass" || cls=="pptslideshowwindowclass";
        }
        internal static bool IsShow(string cls,string title,bool full,bool protectedOpen)
        {
            if (SlideClass(cls)) return true;
            if (!full || title.Contains("演讲者视图") ||
                title.IndexOf("Presenter View",StringComparison.OrdinalIgnoreCase)>=0 ||
                cls.Contains("presenter") || cls=="#32770") return false;
            return title.Contains("幻灯片放映") || title.Contains("幻灯片演示") ||
                title.IndexOf("Slide Show",StringComparison.OrdinalIgnoreCase)>=0 ||
                protectedOpen || WindowInfo.Protected(title);
        }

        // A protected presentation may be hosted by a different POWERPNT process.
        // Enumerate process IDs without requiring access to each sandbox process's modules.
        internal static WindowInfo[] Read(bool previouslyProtected=false)
        {
            var ids=new HashSet<int>();
            foreach (var p in Process.GetProcessesByName("POWERPNT"))
                using (p) ids.Add(p.Id);
            if (ids.Count==0) return new WindowInfo[0];
            var found=new List<WindowInfo>();
            var top=new List<IntPtr>();
            IntPtr front=GetForegroundWindow();
            bool protectedOpen=previouslyProtected;
            EnumWindows(delegate(IntPtr hwnd,IntPtr data) {
                int pid;
                GetWindowThreadProcessId(hwnd,out pid);
                if (ids.Contains(pid) && IsWindowVisible(hwnd))
                {
                    top.Add(hwnd);
                    if (WindowInfo.Protected(Caption(hwnd))) protectedOpen=true;
                }
                return true;
            },IntPtr.Zero);
            foreach (var hwnd in top)
            {
                int pid;
                GetWindowThreadProcessId(hwnd,out pid);
                string cls=Class(hwnd).ToLowerInvariant(), title=Caption(hwnd);
                var screen=Screen.FromHandle(hwnd);
                Rectangle rect=View(hwnd);
                bool full=Full(rect,screen.Bounds);
                bool show=IsShow(cls,title,full,protectedOpen);
                if (!show && cls=="pptframeclass" && protectedOpen)
                {
                    // Some hosts expose the slide surface as a child of the protected frame.
                    EnumChildWindows(hwnd,delegate(IntPtr child,IntPtr unused) {
                        if (IsWindowVisible(child) && SlideClass(Class(child).ToLowerInvariant()) &&
                            Full(View(child),screen.Bounds)) show=true;
                        return !show;
                    },IntPtr.Zero);
                }
                if (!show && (cls!="pptframeclass" || title=="" || title=="PowerPoint" || title=="Microsoft PowerPoint")) continue;
                if (show && rect.Width<80) continue;
                found.Add(new WindowInfo {Title=title, Show=show, Front=front==hwnd, Pid=pid,
                    Handle=hwnd.ToInt64(), Device=screen.DeviceName, ProtectedHost=protectedOpen && show && !SlideClass(cls)});
            }
            // Prefer an actual slide surface over an extra full-screen Office host on the same monitor.
            found.RemoveAll(w=>w.ProtectedHost && found.Exists(v=>v.Show && !v.ProtectedHost && v.Device==w.Device));
            return found.ToArray();
        }
    }
}
