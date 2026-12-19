using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ExileAssist;
internal static class Capture
{
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    internal static bool Current(Target target) => Native.GetForegroundWindow()==target.Window &&
        Native.IsGame(target.Window) && Native.Bounds(target.Window)==target;
    internal static Frame? Once(Target target)
    {
        // Wait for our old transparent window to disappear before the single GDI read.
        DwmFlush();
        if(!Current(target))return null;
        int w=target.Width,h=target.Height;
        byte[] bgra=new byte[checked(w*h*4)];
        var pin=GCHandle.Alloc(bgra,GCHandleType.Pinned);
        try
        {
            using var bitmap=new Bitmap(w,h,w*4,PixelFormat.Format32bppRgb,pin.AddrOfPinnedObject());
            using var surface=Graphics.FromImage(bitmap);
            surface.CopyFromScreen(target.Left,target.Top,0,0,new Size(w,h),CopyPixelOperation.SourceCopy);
            surface.Flush();
        }
        finally{pin.Free();}
        if(!Current(target)){Array.Clear(bgra);return null;}
        return new Frame(w,h,bgra);
    }
}
