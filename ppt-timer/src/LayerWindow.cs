using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace TalkTimer
{
    // Send position and pixels together. Do not mix SetLayeredWindowAttributes
    // (Form.Opacity) with UpdateLayeredWindow on the same HWND.
    internal static class LayerWindow
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            public uint size;
            public int width,height;
            public ushort planes,bits;
            public uint compression,imageSize;
            public int xDpi,yDpi;
            public uint used,important;
        }
        [StructLayout(LayoutKind.Sequential,Pack=1)]
        struct Blend { public byte op,flags,alpha,format; }
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref Header info,uint usage,
            out IntPtr pixels,IntPtr section,uint offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dst,
            ref Point position,ref Size size,IntPtr src,ref Point origin,uint key,ref Blend blend,uint flags);

        public static bool Draw(IntPtr hwnd,Rectangle bounds,int[] frame,byte opacity)
        {
            Size size=bounds.Size;
            if (frame.Length!=size.Width*size.Height) return false;
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero);
            if (dc==IntPtr.Zero) return false;
            IntPtr dib=IntPtr.Zero,old=IntPtr.Zero;
            try
            {
                var header=new Header { size=(uint)Marshal.SizeOf(typeof(Header)),width=size.Width,
                    height=-size.Height,planes=1,bits=32 };
                IntPtr pixels;
                dib=CreateDIBSection(dc,ref header,0,out pixels,IntPtr.Zero,0);
                if (dib==IntPtr.Zero || pixels==IntPtr.Zero) return false;
                Marshal.Copy(frame,0,pixels,frame.Length);
                old=SelectObject(dc,dib);
                if (old==IntPtr.Zero) return false;
                Point position=bounds.Location, origin=Point.Empty;
                var blend=new Blend { alpha=opacity,format=1 };
                return UpdateLayeredWindow(hwnd,IntPtr.Zero,ref position,ref size,dc,ref origin,0,ref blend,2);
            }
            finally
            {
                if (old!=IntPtr.Zero) SelectObject(dc,old);
                if (dib!=IntPtr.Zero) DeleteObject(dib);
                DeleteDC(dc);
            }
        }
    }
}
