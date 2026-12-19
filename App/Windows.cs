using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Interop;
using SkiaSharp;

namespace ExileAssist;

internal static class Frames
{
    public static BitmapSource Copy(SKBitmap image)
    {
        var b=BitmapSource.Create(image.Width,image.Height,96,96,PixelFormats.Pbgra32,null,
            image.GetPixels(),image.ByteCount,image.RowBytes);
        b.Freeze();
        return b;
    }
}

internal sealed class LayerWindow:Window
{
    readonly Image image=new(){Stretch=Stretch.Fill,IsHitTestVisible=false};
    public readonly nint Handle;
    public LayerWindow(HwndSourceHook hook)
    {
        Title="Exile Assist · Game prices";
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;
        WindowStartupLocation=WindowStartupLocation.Manual;
        SizeToContent=SizeToContent.Manual;
        AllowsTransparency=true;
        Background=Brushes.Transparent;
        Width=1;Height=1;
        ShowActivated=false;
        Focusable=false;
        IsHitTestVisible=false;
        ShowInTaskbar=false;
        Topmost=true;
        Content=image;
        Handle=new WindowInteropHelper(this).EnsureHandle();
        var src=HwndSource.FromHwnd(Handle);
        src.AddHook(hook);
        src.CompositionTarget.RenderMode=RenderMode.SoftwareOnly;
        Native.Transparent(Handle);
    }
    public void Paint(Target area,BitmapSource frame)
    {
        Native.Transparent(Handle);
        // Establish the correct monitor and DPI before making any pixels visible.
        Native.Align(Handle,area);
        if(!IsVisible)Show();
        Native.Align(Handle,area);
        Native.Transparent(Handle);
        image.Source=frame;
    }
    public void ClearFrame()
    {
        if(IsVisible) Hide();
        image.Source=null;
    }
}

