using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace ExileAssist;

internal sealed partial class Controller
{
    const int PinId=216,ClearId=217;
    readonly Binding pinKey,clearKey;
    readonly LayerWindow[] rings=new LayerWindow[Towers.Limit];
    CancellationTokenSource? pinTask;
    ConcurrentQueue<Point> requests=new();
    Target? pinArea;
    string pinState="",scanStatus="",pinCount="";
    long pinUntil;
    bool pinWarning,pinHidden;
    int focusEpoch;
    void HidePins(){
        if(pinHidden)return;
        pinHidden=true;
        Interlocked.Increment(ref focusEpoch);
        foreach(var w in rings)w.ClearFrame();
    }
    void ClearPin(string status="")
    {
        pinTask?.Cancel();pinTask=null;pinArea=null;pinHidden=false;
        foreach(var w in rings)w.ClearFrame();
        pinCount="";pinState=status;pinUntil=Environment.TickCount64+1900;
    }
    void PinFocus(Target? active,long now)
    {
        pinKey.Want(active.HasValue?0x79:0);
        clearKey.Want(active.HasValue?0x7A:0);
        if(pinArea is Target area && active!=area){
            if(active.HasValue || !Native.IsWindow(area.Window))ClearPin();
            else HidePins();
        }
        if(now>pinUntil)pinState="";
        if((pinKey.Failed||clearKey.Failed)&&!pinWarning){
            pinWarning=true;Tip("Tower keys busy","Close other apps using F10 or F11.",true);
        }
    }
    void AddPin(Target t)
    {
        Dismiss();
        var p=System.Windows.Forms.Cursor.Position;
        int x=p.X-t.Left,y=p.Y-t.Top,r=MapPin.Radius(t.Height);
        if(x<r||y<r||x>=t.Width-r||y>=t.Height-r){pinState="Aim at icon";pinUntil=Environment.TickCount64+1600;return;}
        if(pinTask!=null){requests.Enqueue(new(x,y));return;}
        pinArea=t;
        var pictures=new BitmapSource[Towers.Limit];
        for(int i=0;i<pictures.Length;i++){
            using var ring=renderer.TowerBadge(t.Height,i+1);
            pictures[i]=Frames.Copy(ring);
        }
        var source=pinTask=new CancellationTokenSource();
        var queue=requests=new();
        queue.Enqueue(new(x,y));
        _=Task.Run(()=>FollowMap(t,pictures,source,queue));
    }
    async Task FollowMap(Target t,BitmapSource[] pictures,CancellationTokenSource source,ConcurrentQueue<Point> queue)
    {
        var cancel=source.Token;
        string end="Pin lost";
        try{
            int width=t.Width,height=t.Height;
            var buffer=new byte[width*height*4];
            var memory=GCHandle.Alloc(buffer,GCHandleType.Pinned);
            try{
                using var bitmap=new Bitmap(width,height,width*4,PixelFormat.Format32bppRgb,memory.AddrOfPinnedObject());
                using var g=Graphics.FromImage(bitmap);
                var group=new MapMemory(width,height);
                var last=new (int X,int Y,bool Visible)[Towers.Limit];
                int epoch=Volatile.Read(ref focusEpoch);
                async Task Pause(){
                    await app.Dispatcher.InvokeAsync(()=>{if(source==pinTask)HidePins();},DispatcherPriority.Input,cancel);
                    Array.Clear(buffer);
                    do {await Task.Delay(100,cancel);}while(!Capture.Current(t));
                }
                while(!cancel.IsCancellationRequested){
                    long start=Environment.TickCount64;
                    if(!Capture.Current(t)){await Pause();continue;}
                    int now=Volatile.Read(ref focusEpoch);
                    if(now!=epoch){
                        group.Suspend();Array.Clear(last);epoch=now;
                    }
                    try{
                        g.CopyFromScreen(t.Left,t.Top,0,0,bitmap.Size,CopyPixelOperation.SourceCopy);
                        g.Flush();
                    }catch(System.ComponentModel.Win32Exception)when(!Capture.Current(t)){await Pause();continue;}
                    if(!Capture.Current(t)){await Pause();continue;}
                    group.Update(buffer);
                    string? note=null;
                    while(queue.TryDequeue(out var pt)){
                        note=group.Add(pt.X,pt.Y,buffer);
                    }
                    if(group.Count==0){end=note??"Aim at icon";break;}
                    await app.Dispatcher.InvokeAsync(()=>{
                        if(stopped||source!=pinTask||epoch!=focusEpoch)return;
                        if(!Capture.Current(t)){HidePins();return;}
                        pinHidden=false;
                        if(note!=null){pinState=note;pinUntil=Environment.TickCount64+1600;}
                        pinCount=!group.Located?"Searching":group.Visible==group.Count?$"{group.Count}/6 pins":$"{group.Visible}/{group.Count} in view";
                        for(int i=0;i<group.Count;i++){
                            var cur=group.At(i);
                            if(cur==last[i])continue;
                            last[i]=cur;
                            if(!cur.Visible){rings[i].ClearFrame();continue;}
                            var pic=pictures[i];
                            rings[i].Paint(new(t.Window,t.Left+cur.X-pic.PixelWidth/2,t.Top+cur.Y-pic.PixelHeight/2,pic.PixelWidth,pic.PixelHeight),pic);
                        }
                    },DispatcherPriority.Input,cancel);
                    await Task.Delay(Math.Max(1,(width*height>5000000?66:40)-(int)(Environment.TickCount64-start)),cancel);
                }
            }finally{memory.Free();Array.Clear(buffer);}
        }catch(OperationCanceledException){}
        catch(Exception){end="Pin unavailable";}
        finally{Dispatch(()=>{if(pinTask==source)ClearPin(end);source.Dispose();});}
    }
}
