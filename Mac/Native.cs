using System.Runtime.InteropServices;
using ExileAssist;

internal static unsafe partial class Native
{
    const string lib="ExileNative";
    [LibraryImport(lib)] internal static partial void ea_run(delegate* unmanaged[Cdecl]<int,int,int,void> send);
    [LibraryImport(lib)] internal static partial void ea_wake();
    [LibraryImport(lib)] private static partial int ea_grab(int window,int w,int h,byte* pixels);
    [LibraryImport(lib)] private static partial int ea_target(int* values);
    [LibraryImport(lib)] private static partial void ea_cursor(int* values);
    [LibraryImport(lib)] private static partial int ea_bind(int key,int on);
    [LibraryImport(lib)] private static partial void ea_watch(int on);
    [LibraryImport(lib)] internal static partial void ea_layer(int id,nint pixels,int x,int y,int w,int h);
    [LibraryImport(lib)] internal static partial void ea_hide(int id);
    [LibraryImport(lib,StringMarshalling=StringMarshalling.Utf8)] internal static partial void ea_menu(string title,string state,string leagues,string current,int key);
    [LibraryImport(lib)] internal static partial void ea_quit();
    [LibraryImport(lib)] private static partial nint ea_game_folder();
    [LibraryImport(lib)] private static partial nint ea_choose_log();
    [LibraryImport(lib,StringMarshalling=StringMarshalling.Utf8)] private static partial nint ea_profile(string names,string current,string note);
    [LibraryImport(lib)] private static partial void ea_free(nint text);

    internal static Target? Find()
    {
        int* v=stackalloc int[5];
        return ea_target(v)!=0 && Session.Valid(v[3],v[4])?new(v[0],v[1],v[2],v[3],v[4]):null;
    }
    internal static (int X,int Y) Cursor(){int* v=stackalloc int[2];ea_cursor(v);return (v[0],v[1]);}
    // 0 captured, 1 Screen Recording not allowed, 2 failed
    internal static int Grab(Target t,byte[] pixels){fixed(byte* p=pixels)return ea_grab((int)t.Window,t.Width,t.Height,p);}
    internal static Binding Key(int key)=>new(k=>ea_bind(k,1)!=0,()=>{for(int k=key;k!=0;k=k==0x78?0x76:0)ea_bind(k,0);});
    internal static void Watch(bool on)=>ea_watch(on?1:0);
    static string? Take(nint p){if(p==0)return null;var s=Marshal.PtrToStringUTF8(p);ea_free(p);return s;}
    internal static string? GameFolder()=>Take(ea_game_folder());
    internal static string? ChooseLog()=>Take(ea_choose_log());
    internal static string? Profile(string names,string current,string note)=>Take(ea_profile(names,current,note));
}
