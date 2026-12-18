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
    internal class Snapshot
    {
        public string Editor = "", Preferred = "";
        public List<string> Shows = new List<string>();
        public Dictionary<string,string> Devices = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    }

    // One short-lived COM graph per sample. Never create an Office instance or activate a window.
    internal sealed class Probe : IDisposable
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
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
            return Track(obj.GetType().InvokeMember(name, BindingFlags.GetProperty | BindingFlags.InvokeMethod,
                null, obj, args));
        }
        object Try(object obj, string name)
        {
            try { return Get(obj, name); } catch (Exception) { return null; }
        }
        object App()
        {
            try { return Track(Marshal.GetActiveObject("PowerPoint.Application")); }
            catch (COMException)
            {
                // Office may delay ROT registration until the first focus change.
                IntPtr frame = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "PPTFrameClass", null);
                IntPtr pane = FindWindowEx(frame, IntPtr.Zero, "paneClassDC", null);
                object window;
                Guid dispatch = new Guid("00020400-0000-0000-C000-000000000046");
                if (frame != IntPtr.Zero && pane != IntPtr.Zero &&
                    AccessibleObjectFromWindow(pane, 0xfffffff0, ref dispatch, out window) == 0)
                    return Get(Track(window), "Application");
                throw;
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
            object windows = Get(app, "SlideShowWindows");
            int count = Convert.ToInt32(Get(windows, "Count"));
            IntPtr front = GetForegroundWindow();
            for (int i = 1; i <= count; i++)
            {
                object win = Get(windows, "Item", i);
                string key = Key(Get(win, "Presentation"));
                s.Shows.Add(key);
                IntPtr hwnd = new IntPtr(Convert.ToInt32(Try(win, "HWND")));
                if (!IsWindow(hwnd) && count == 1)
                    hwnd = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "screenClass", null);
                if (IsWindow(hwnd))
                {
                    if (hwnd == front) s.Preferred = key;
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
            if (count != 1)
            {
                object deck = Try(app, "ActivePresentation");
                if (deck != null) s.Editor = Key(deck);
                if (s.Preferred == "") s.Preferred = s.Editor;
            }
            return s;
        }
        public void Dispose()
        {
            while (refs.Count != 0) Marshal.ReleaseComObject(refs.Pop());
        }

        public static void Start(Action<Snapshot> update, Func<bool> enabled)
        {
            var worker = new Thread(delegate() {
                while (true)
                {
                    if (enabled())
                    {
                        Snapshot s = null;
                        try { using (var probe = new Probe()) s = probe.Read(); }
                        catch (Exception ex) { Debug.WriteLine(ex); } // Busy Office is unknown, not an exit.
                        update(s);
                    }
                    Thread.Sleep(600);
                }
            });
            worker.SetApartmentState(ApartmentState.STA);
            worker.IsBackground = true;
            worker.Start();
        }
    }
}
