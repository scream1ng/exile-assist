using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
    readonly PinPress press=new();
    readonly DispatcherTimer holdTimer=new(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(15)};
    readonly record struct PinRequest(int X,int Y,int RemoveNumber=0);
    readonly List<MapMemory.Marker> visiblePins=[];
    readonly List<LayerWindow> rings=[];
    CancellationTokenSource? pinTask;
    ConcurrentQueue<PinRequest> requests=new();
    Target? pinArea;
    string pinState="",scanStatus="",pinCount="";
    long pinUntil;
    bool pinWarning,pinHidden;
    int focusEpoch;
    void HidePins(){
        CancelPress();
        if(pinHidden)return;
        pinHidden=true;visiblePins.Clear();
        Interlocked.Increment(ref focusEpoch);
        foreach(var w in rings)w.ClearFrame();
    }
    void ClearPin(string status="")
    {
        pinTask?.Cancel();pinTask=null;pinArea=null;pinHidden=false;
        foreach(var w in rings)w.Close();
        rings.Clear();visiblePins.Clear();CancelPress();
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
    void CancelPress()
    {
        press.Cancel();holdTimer.Stop();
        if(pinState=="Hold to clear")pinState="";
    }
    void BeginPress(Target t)
    {
        if(pinTask==null||pinArea!=t||pinHidden)return;
        var cursor=System.Windows.Forms.Cursor.Position;
        int number=MapMemory.Pick(visiblePins,cursor.X-t.Left,cursor.Y-t.Top,t.Height);
        long now=Environment.TickCount64;
        press.Begin(number,now);
        pinState="Hold to clear";pinUntil=now+PinPress.HoldMs+200;
        holdTimer.Start();
        PollPress();
    }
    void PollPress()
    {
        bool focused=!stopped&&!dialog&&!pinHidden&&pinArea is Target area&&Capture.Current(area);
        var result=press.Poll(Environment.TickCount64,focused&&Native.F11Down(),focused);
        if(press.Active)return;
        CancelPress();
        if(result==PinPress.Result.ClearAll){ClearPin("Cleared");return;}
        if(result!=PinPress.Result.Single)return;
        if(press.Number==0){pinState="No pin here";pinUntil=Environment.TickCount64+1200;return;}
        requests.Enqueue(new(0,0,press.Number));
    }
    void AddPin(Target t)
    {
        Dismiss();
        var p=System.Windows.Forms.Cursor.Position;
        int x=p.X-t.Left,y=p.Y-t.Top,r=MapPin.Radius(t.Height);
        if(x<r||y<r||x>=t.Width-r||y>=t.Height-r){pinState="Aim at icon";pinUntil=Environment.TickCount64+1600;return;}
        if(pinTask!=null){requests.Enqueue(new(x,y));return;}
        pinArea=t;
        var source=pinTask=new CancellationTokenSource();
        var queue=requests=new();
        queue.Enqueue(new(x,y));
        _=Task.Run(()=>FollowMap(t,source,queue));
    }
    async Task FollowMap(Target t,CancellationTokenSource source,ConcurrentQueue<PinRequest> queue)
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
                var moves=new List<Native.Move>();
                var last=new List<((int X,int Y,bool Visible) Location,CurrencyMode Tier,BitmapSource Picture)>();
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
                        group.Suspend();last.Clear();epoch=now;
                    }
                    try{
                        g.CopyFromScreen(t.Left,t.Top,0,0,bitmap.Size,CopyPixelOperation.SourceCopy);
                        g.Flush();
                    }catch(System.ComponentModel.Win32Exception)when(!Capture.Current(t)){await Pause();continue;}
                    if(!Capture.Current(t)){await Pause();continue;}
                    group.Update(buffer);
                    string? note=null;
                    while(queue.TryDequeue(out var pt)){
                        if(pt.RemoveNumber==0)note=group.Add(pt.X,pt.Y,buffer);
                        else if(group.Remove(pt.RemoveNumber)){
                            note=$"Removed #{pt.RemoveNumber}";
                            last.Clear();
                        }
                    }
                    if(group.Count==0){end=note??"Aim at icon";break;}
                    await app.Dispatcher.InvokeAsync(()=>{
                        if(stopped||source!=pinTask||epoch!=focusEpoch)return;
                        if(!Capture.Current(t)){HidePins();return;}
                        pinHidden=false;
                        visiblePins.Clear();
                        while(rings.Count>group.Count){
                            rings[^1].Close();rings.RemoveAt(rings.Count-1);
                        }
                        if(note!=null){pinState=note;pinUntil=Environment.TickCount64+1600;}
                        pinCount=!group.Located?"Searching":group.Visible==group.Count?group.Count==1?"1 pin":$"{group.Count} pins":$"{group.Visible}/{group.Count} in view";
                        moves.Clear();
                        for(int i=0;i<group.Count;i++){
                            var cur=group.At(i);
                            int number=group.Number(i);
                            if(cur.Visible)visiblePins.Add(new(number,cur.X,cur.Y));
                            var tier=group.Tier(i);
                            if(i<last.Count && last[i].Location==cur && last[i].Tier==tier)continue;
                            if(i==rings.Count)rings.Add(new LayerWindow(WindowMessage));
                            BitmapSource pic;
                            if(i<last.Count && last[i].Tier==tier)pic=last[i].Picture;
                            else{
                                using var badge=renderer.TowerBadge(height,number,tier);
                                pic=Frames.Copy(badge);
                            }
                            bool moveOnly=i<last.Count && last[i].Location.Visible && cur.Visible &&
                                last[i].Tier==tier && rings[i].IsVisible;
                            if(i==last.Count)last.Add((cur,tier,pic));
                            else last[i]=(cur,tier,pic);
                            if(!cur.Visible){rings[i].ClearFrame();continue;}
                            if(moveOnly){
                                moves.Add(new(rings[i].Handle,t.Left+cur.X-pic.PixelWidth/2,t.Top+cur.Y-pic.PixelHeight/2));
                                continue;
                            }
                            rings[i].Paint(new(t.Window,t.Left+cur.X-pic.PixelWidth/2,t.Top+cur.Y-pic.PixelHeight/2,pic.PixelWidth,pic.PixelHeight),pic);
                        }
                        Native.MoveTogether(moves);
                    },DispatcherPriority.Input,cancel);
                    int interval=width*height>5000000?66:40;
                    if(group.Moving)interval/=2;
                    await Task.Delay(Math.Max(1,interval-(int)(Environment.TickCount64-start)),cancel);
                }
            }finally{memory.Free();Array.Clear(buffer);}
        }catch(OperationCanceledException){}
        catch(Exception){end="Pin unavailable";}
        finally{Dispatch(()=>{if(pinTask==source)ClearPin(end);source.Dispose();});}
    }
}
