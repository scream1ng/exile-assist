using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace ExileAssist;

internal static class Native
{
    internal const int HotKey=0x0312, WMInput=0x00FF, HitTest=0x84, MouseActivate=0x21;
    const uint NoRepeat=0x4000;
    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct Point { public int X,Y; }
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(nint hwnd,StringBuilder text,int count);
    [DllImport("user32.dll")] static extern bool GetClientRect(nint hwnd,out Rect bounds);
    [DllImport("user32.dll")] static extern bool ClientToScreen(nint hwnd,ref Point topLeft);
    [DllImport("user32.dll")] internal static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(nint hwnd,int id,uint modifiers,uint vk);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool UnregisterHotKey(nint hwnd,int id);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW",SetLastError=true)] static extern nint GetStyle(nint hwnd,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW",SetLastError=true)] static extern nint SetStyle(nint hwnd,int index,nint value);
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPos(nint hwnd,nint order,int x,int y,int w,int h,uint flags);

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    internal readonly record struct Move(nint Window,int X,int Y);
    [DllImport("user32.dll")] static extern nint BeginDeferWindowPos(int count);
    [DllImport("user32.dll")] static extern nint DeferWindowPos(nint batch,nint hwnd,nint order,int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll")] static extern bool EndDeferWindowPos(nint batch);
    internal static void MoveTogether(System.Collections.Generic.List<Move> moves)
    {
        if(moves.Count==0)return;
        const uint flags=0x1|0x4|0x10|0x200; // Keep size, Z-order, focus and owner order.
        var batch=BeginDeferWindowPos(moves.Count);
        foreach(var m in moves){
            if(batch==0)break;
            batch=DeferWindowPos(batch,m.Window,0,m.X,m.Y,0,0,flags);
        }
        if(batch!=0 && EndDeferWindowPos(batch))return;
        foreach(var m in moves)SetWindowPos(m.Window,0,m.X,m.Y,0,0,flags);
    }
    internal static bool F11Down()=>GetAsyncKeyState(0x7A)<0;
    internal static bool Bind(nint hwnd,int id,int key)=>RegisterHotKey(hwnd,id,NoRepeat,(uint)key);
    internal static bool IsGame(nint hwnd)
    {
        var title=new StringBuilder(128);
        return hwnd!=0 && GetWindowText(hwnd,title,title.Capacity)>0 && Session.GameTitle(title.ToString());
    }
    internal static Target? Bounds(nint hwnd)
    {
        Point p=default;
        if(hwnd==0 || IsIconic(hwnd) || !GetClientRect(hwnd,out var r) || !ClientToScreen(hwnd,ref p))return null;
        int w=r.Right-r.Left,h=r.Bottom-r.Top;
        return Session.Valid(w,h)?new(hwnd,p.X,p.Y,w,h):null;
    }
    internal static void Transparent(nint hwnd)
    {
        const int index=-20, required=0x08000000|0x00000020|0x00000080; // no activate, transparent, tool window
        nint style=GetStyle(hwnd,index);
        if(SetStyle(hwnd,index,style | required)==0 && Marshal.GetLastPInvokeError()!=0)
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        if((GetStyle(hwnd,index)&required)!=required)
            throw new InvalidOperationException("Could not set click-through mode.");
    }
    internal static void Align(nint hwnd,Target t)
    {
        // HWND_TOPMOST. Never activate, change owner order or send input to the other window.
        if(!SetWindowPos(hwnd,-1,t.Left,t.Top,t.Width,t.Height,0x10|0x200|0x20))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    // While prices are displayed, use mouse button and wheel flags to
    // expire the overlay. No keyboard hook, cursor tracking or input injection.
    [StructLayout(LayoutKind.Sequential)]
    struct Device{public ushort UsagePage,Usage; public uint Flags; public nint Hwnd;}
    [StructLayout(LayoutKind.Explicit, Size=64)]
    struct MousePacket{
        [FieldOffset(0)]public uint Type;
        [FieldOffset(28)]public ushort Flags; // 24-byte RAWINPUTHEADER + 4 on Windows x64
    }
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool RegisterRawInputDevices(ref Device device,uint count,uint size);
    [DllImport("user32.dll",SetLastError=true)]
    static extern uint GetRawInputData(nint packet,uint flag,out MousePacket data,ref uint size,uint headerSize);
    internal static bool MouseDismissal(nint hwnd)
    {
        Device mouse=new(){UsagePage=1,Usage=2,Flags=hwnd==0?1u:0x100u,Hwnd=hwnd};
        return RegisterRawInputDevices(ref mouse,1,(uint)Marshal.SizeOf<Device>());
    }
    internal static bool ClickOrScroll(nint packet)
    {
        uint size=64;
        uint read=GetRawInputData(packet,0x10000003,out var data,ref size,24);
        return read>=30 && read<=64 && data.Type==0 && (data.Flags&0x0D55)!=0;
    }
}
