using System.Collections.Concurrent;
using ExileAssist;

// Follows App/Mark.cs: numbered pins that stay on the map while it moves.
internal static partial class Program
{
    readonly record struct PinRequest(int X,int Y,int RemoveNumber=0);
    static readonly PinPress press=new();
    static readonly List<MapMemory.Marker> visiblePins=[];
    static readonly List<((int X,int Y,bool Visible) Location,CurrencyMode Tier,int Number)> rings=[];
    static CancellationTokenSource? pinTask;
    static ConcurrentQueue<PinRequest> requests=new();
    static Target? pinArea;
    static string pinState="",pinCount="";
    static long pinUntil;
    static bool pinHidden,clearDown;
    static int focusEpoch;

    static void HideRings(){for(int i=0;i<rings.Count;i++)Native.ea_hide(Pins+i);rings.Clear();}
    static void HidePins()
    {
        CancelPress();
        if(pinHidden)return;
        pinHidden=true;visiblePins.Clear();
        Interlocked.Increment(ref focusEpoch);
        HideRings();
    }
    static void ClearPin(string status="")
    {
        pinTask?.Cancel();pinTask=null;pinArea=null;pinHidden=false;
        HideRings();visiblePins.Clear();CancelPress();
        pinCount="";pinState=status;pinUntil=Environment.TickCount64+1900;
    }
    static void PinFocus(Target? active,long now)
    {
        pinKey.Want(active.HasValue?0x79:0);clearKey.Want(active.HasValue?0x7A:0);
        if(pinArea is Target area && active!=area){if(active.HasValue)ClearPin();else HidePins();}
        if(now>pinUntil)pinState="";
    }
    static void CancelPress(){press.Cancel();if(pinState=="Hold to clear")pinState="";}
    static void BeginPress(Target t)
    {
        if(pinTask==null||pinArea!=t||pinHidden)return;
        clearDown=true;
        var p=Native.Cursor();
        long now=Environment.TickCount64;
        press.Begin(MapMemory.Pick(visiblePins,p.X,p.Y,t.Height),now);
        pinState="Hold to clear";pinUntil=now+PinPress.HoldMs+200;
        _=Task.Run(async ()=>{
            while(press.Active){await Task.Delay(15);Dispatch(PollPress);}
        });
    }
    static void PollPress()
    {
        if(!press.Active)return;
        bool focused=!dialog&&!pinHidden&&pinArea is Target area&&session.Foreground==area;
        var result=press.Poll(Environment.TickCount64,focused&&clearDown,focused);
        if(press.Active)return;
        CancelPress();
        if(result==PinPress.Result.ClearAll){ClearPin("Cleared");return;}
        if(result!=PinPress.Result.Single)return;
        if(press.Number==0){pinState="No pin here";pinUntil=Environment.TickCount64+1200;return;}
        requests.Enqueue(new(0,0,press.Number));
    }
    static void AddPin(Target t)
    {
        Dismiss();
        var (x,y)=Native.Cursor();
        int r=MapPin.Radius(t.Height);
        if(x<r||y<r||x>=t.Width-r||y>=t.Height-r){pinState="Aim at icon";pinUntil=Environment.TickCount64+1600;return;}
        if(pinTask!=null){requests.Enqueue(new(x,y));return;}
        pinArea=t;
        var source=pinTask=new CancellationTokenSource();
        var queue=requests=new();
        queue.Enqueue(new(x,y));
        _=Task.Run(()=>FollowMap(t,source,queue));
    }
    static Task OnMain(Action action,CancellationToken cancel)
    {
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatch(()=>{try{action();done.TrySetResult();}catch(Exception e){done.TrySetException(e);}});
        return done.Task.WaitAsync(cancel);
    }
    static async Task FollowMap(Target t,CancellationTokenSource source,ConcurrentQueue<PinRequest> queue)
    {
        var cancel=source.Token;
        string end="Pin lost";
        var buffer=new byte[t.Width*t.Height*4];
        try{
            var group=new MapMemory(t.Width,t.Height);
            int epoch=Volatile.Read(ref focusEpoch),failures=0;
            while(!cancel.IsCancellationRequested){
                long start=Environment.TickCount64;
                if(!Current(t)){
                    await OnMain(()=>{if(source==pinTask)HidePins();},cancel);
                    Array.Clear(buffer);
                    do{await Task.Delay(100,cancel);}while(!Current(t));
                    continue;
                }
                int now=Volatile.Read(ref focusEpoch);
                if(now!=epoch){group.Suspend();epoch=now;}
                int code=Native.Grab(t,buffer);
                if(code!=0){
                    if(code==1){end="Allow recording";break;}
                    if(++failures>20){end="Capture failed";break;}
                    await Task.Delay(100,cancel);continue;
                }
                failures=0;
                if(!Current(t))continue;
                group.Update(buffer);
                string? note=null;
                while(queue.TryDequeue(out var pt)){
                    if(pt.RemoveNumber==0)note=group.Add(pt.X,pt.Y,buffer);
                    else if(group.Remove(pt.RemoveNumber))note=$"Removed #{pt.RemoveNumber}";
                }
                if(group.Count==0){end=note??"Aim at icon";break;}
                await OnMain(()=>{
                    if(source!=pinTask||epoch!=focusEpoch)return;
                    if(session.Foreground!=t){HidePins();return;}
                    pinHidden=false;
                    ShowPins(t,group);
                    if(note!=null){pinState=note;pinUntil=Environment.TickCount64+1600;}
                },cancel);
                int interval=t.Width*t.Height>5000000?66:40;
                if(group.Moving)interval/=2;
                await Task.Delay(Math.Max(1,interval-(int)(Environment.TickCount64-start)),cancel);
            }
        }catch(OperationCanceledException){}
        catch(Exception e){Console.Error.WriteLine(e);end="Pin unavailable";}
        finally{Array.Clear(buffer);Dispatch(()=>{if(pinTask==source)ClearPin(end);source.Dispose();});}
    }
    static void ShowPins(Target t,MapMemory group)
    {
        visiblePins.Clear();
        while(rings.Count>group.Count){rings.RemoveAt(rings.Count-1);Native.ea_hide(Pins+rings.Count);}
        pinCount=!group.Located?"Searching":group.Visible==group.Count?group.Count==1?"1 pin":$"{group.Count} pins":$"{group.Visible}/{group.Count} in view";
        for(int i=0;i<group.Count;i++){
            var next=(Location:group.At(i),Tier:group.Tier(i),Number:group.Number(i));
            if(next.Location.Visible)visiblePins.Add(new(next.Number,next.Location.X,next.Location.Y));
            bool known=i<rings.Count;
            if(known && rings[i]==next)continue;
            bool moveOnly=known && rings[i].Location.Visible && rings[i].Tier==next.Tier && rings[i].Number==next.Number;
            if(known)rings[i]=next;else rings.Add(next);
            if(!next.Location.Visible){Native.ea_hide(Pins+i);continue;}
            using var badge=renderer.TowerBadge(t.Height,next.Number,next.Tier);
            Native.ea_layer(Pins+i,moveOnly?0:badge.GetPixels(),next.Location.X-badge.Width/2,next.Location.Y-badge.Height/2,badge.Width,badge.Height);
        }
    }
}
