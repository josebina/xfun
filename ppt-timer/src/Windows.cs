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
        internal static WindowInfo[] Read()
        {
            var found=new List<WindowInfo>();
            IntPtr front=GetForegroundWindow();
            EnumWindows(delegate(IntPtr hwnd,IntPtr data) {
                if (!IsWindowVisible(hwnd)) return true;
                string cls=Class(hwnd).ToLowerInvariant();
                bool show=cls=="screenclass" || cls=="pptslideshowwindowclass";
                if (!show && cls!="pptframeclass") return true;
                int pid;
                GetWindowThreadProcessId(hwnd,out pid);
                try
                {
                    using (var process=Process.GetProcessById(pid))
                        if (!process.ProcessName.Equals("POWERPNT",StringComparison.OrdinalIgnoreCase)) return true;
                    var title=new StringBuilder(1024);
                    GetWindowText(hwnd,title,title.Capacity);
                    string caption=title.ToString().Trim();
                    if (!show && (caption=="" || caption=="PowerPoint" || caption=="Microsoft PowerPoint")) return true;
                    if (show && View(hwnd).Width<80) return true;
                    found.Add(new WindowInfo { Title=caption, Show=show, Front=front==hwnd, Pid=pid,
                        Handle=hwnd.ToInt64(), Device=Screen.FromHandle(hwnd).DeviceName });
                }
                catch (Exception ex) { Debug.WriteLine(ex); }
                return true;
            },IntPtr.Zero);
            return found.ToArray();
        }
    }
}
