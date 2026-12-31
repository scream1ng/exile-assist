using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ExileAssist;
using SkiaSharp;

// Follows App/Program.cs. Native.swift owns the windows, keys and menu bar, and calls back on the main thread only.
internal static partial class Program
{
    const int Prices=0,Bar=1,Guide=2,Menu=3,Pins=10; // layer numbers
    static readonly string version=typeof(Program).Assembly.GetName().Version!.ToString(3);
    static readonly string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ExileAssist");
    static string SettingsFile=>Path.Combine(folder,"mac.txt");
    static readonly ConcurrentQueue<Action> queue=new();
    static readonly Renderer renderer=new();
    static readonly Session session=new();
    static readonly SemaphoreSlim worker=new(1,1);
    static readonly Task<IconIndex> icons=Task.Run(()=>new IconIndex());
    static readonly Task<Ocr?> engine=Task.Run<Ocr?>(()=>{try{return new Ocr();}catch(Exception){return null;}});
    static readonly Binding scan=Native.Key(Session.F9),escape=Native.Key(Session.Escape),settings=Native.Key(0x72),
        currency=Native.Key(0x75),act=Native.Key(0x74),done=Native.Key(0x73),undo=Native.Key(0x71),pinKey=Native.Key(0x79),clearKey=Native.Key(0x7A);
    static readonly UpdateView update=new(version+" Mac",UpdatePhase.Idle);
    static CancellationTokenSource prices=new();
    static CancellationTokenSource? pending;
    static Task refreshing=Task.CompletedTask;
    static Market market=null!;
    static GuideView guide=null!;
    static Result? displayed;
    static Target? settingsTarget;
    static object? current; // Boxed Target, readable from the worker threads.
    static bool shown,dialog;
    static string scanStatus="",menuKey="";
    static long noticeUntil;
    static int hover=-1;
    static float factor=1;
    static Timer? clock;

    static unsafe void Main()=>Native.ea_run(&OnEvent);
    static void Dispatch(Action action){queue.Enqueue(action);Native.ea_wake();}
    static bool Current(Target t)=>Volatile.Read(ref current) is Target now && now==t;
    static void Guard(Action action)
    {
        // An exception must not cross into Swift.
        try{action();}
        catch(Exception e){Console.Error.WriteLine(e);}
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    static void OnEvent(int kind,int a,int b)=>Guard(()=>{
        switch(kind){
            case 1:Start();break;
            case 2:Watch();break;
            case 3:Watch();if(!dialog && session.Foreground is Target t)Press(t,a);break;
            case 4:if(a==0x7A)clearDown=false;break;
            case 5:if(shown||settingsTarget.HasValue)Dismiss();break;
            case 6:while(queue.TryDequeue(out var action))Guard(action);break;
            case 7:var names=Leagues();if(a<names.Length)ChooseLeague(names[a]);break;
            case 8:Refresh();break;
            case 9:Switch(a);break;
            case 10:
                int next=a<0?-1:guide.Hit(a/factor,b/factor);
                if(next!=hover){hover=next;PaintMenu();}
                break;
            case 11:Click(a<0?~a:a,b,a<0);break;
        }
    });
    static void Start()
    {
        string league=Feeds.DefaultLeague;
        try{
            var s=File.ReadAllLines(SettingsFile);
            if(s.Length>=2){
                if(Enum.TryParse<CurrencyMode>(s[0],out var mode) && Enum.IsDefined(mode))renderer.Mode=mode;
                if(Feeds.ValidLeague(s[1]))league=s[1];
            }
            if(s.Length==8){
                if(bool.TryParse(s[2],out bool stacks))renderer.StackTotals=stacks;
                if(int.TryParse(s[3],out int key) && key is Session.F9 or 0x76)session.Configure(key);
                renderer.Restore(s[4..]);
            }
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        guide=new(Coach.Load(CampaignFile));
        market=CreateMarket(league);
        Refresh();
        clock=new(_=>Dispatch(Refresh),null,TimeSpan.FromMinutes(30),TimeSpan.FromMinutes(30));
    }
    static void Save()
    {
        try{
            Directory.CreateDirectory(folder);
            File.WriteAllLines(SettingsFile,[renderer.Mode.ToString(),market.League,renderer.StackTotals.ToString(),session.Key.ToString(),..renderer.Preferences()]);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){Console.Error.WriteLine(e.Message);}
    }

    // Market
    static string State()=>market.Status+" · "+market.Snapshot.Items.Length+" entries"+(refreshing.IsCompleted?"":" · checking");
    static string[] Leagues()=>market.Choices.Prepend(market.League).Distinct().ToArray();
    static Market CreateMarket(string league)
    {
        var value=new Market(folder,league);
        value.Changed+=()=>Dispatch(()=>{
            if(market!=value||displayed==null||!shown||session.Foreground is not Target t)return;
            var next=displayed.Reprice(value.Snapshot);
            if(!ReferenceEquals(next,displayed)){displayed=next;Paint(t,displayed);}
        });
        return value;
    }
    static void Refresh()
    {
        if(!refreshing.IsCompleted)return;
        var value=market;var token=prices.Token;
        refreshing=Task.Run(async ()=>{
            try{await value.Refresh(token).ConfigureAwait(false);}
            catch(Exception e)when(e is OperationCanceledException or ObjectDisposedException){}
        });
    }
    static void ChooseLeague(string league)
    {
        if(league==market.League)return;
        if(!settingsTarget.HasValue)Dismiss();
        prices.Cancel();market.Dispose();prices.Dispose();
        prices=new();market=CreateMarket(league);refreshing=Task.CompletedTask;
        Save();Refresh();
    }

    // Keys and focus
    static void Switch(int key)
    {
        if(!settingsTarget.HasValue)Dismiss();
        scan.Want(0);session.Configure(key);Save();Watch();
    }
    static void Watch()
    {
        if(dialog||market==null)return;
        long now=Environment.TickCount64;
        var active=Native.Find();
        Volatile.Write(ref current,active);
        session.Focus(active,now);
        if(shown && !session.Visible || settingsTarget.HasValue && settingsTarget!=active)Dismiss();
        int Want(int key)=>active.HasValue?key:0;
        currency.Want(Want(0x75));settings.Want(Want(0x72));scan.Want(Want(session.Key));
        if(shown && noticeUntil>0 && now>=noticeUntil && active is Target t)
        {
            noticeUntil=0;
            if(displayed!=null)Paint(t,displayed);
            else if(pending==null)Dismiss();
            else Paint(t,Message(t,"Checking visible items…"));
        }
        if(settingsTarget.HasValue)SyncSettings();
        PinFocus(active,now);TickGuide(active,now);
        string state=State(),key=state+market.League+session.Key+market.Choices.Length;
        if(key!=menuKey){
            menuKey=key;
            Native.ea_menu("Exile Assist   v"+version+"      ⌘8 in game",state,string.Join('\n',Leagues()),market.League,session.Key);
        }
    }
    static void Press(Target t,int key)
    {
        if(key==0x79){AddPin(t);return;}
        if(key==0x7A){BeginPress(t);return;}
        if(key==Session.Escape){Dismiss();return;}
        if(key==0x75){ChangeCurrency(t);return;}
        if(key==0x73){if(guide.Data.Finish(Environment.TickCount64))guide.Data.Save(CampaignFile);return;}
        if(key==0x71){if(guide.Data.Undo(Environment.TickCount64))guide.Data.Save(CampaignFile);return;}
        if(key is 0x74 or 0x72)
        {
            bool checklist=key==0x74,closing=settingsTarget.HasValue && (guide.Tab==4)==checklist;
            guide.Tab=checklist?4:0;
            if(checklist){guide.Follow();int warn=guide.Data.WarningAct();if(warn>0)guide.Review(warn);}
            collapse=Environment.TickCount64+10000;
            Dismiss();
            if(closing)return;
            escape.Want(Session.Escape);Native.Watch(true);
            settingsTarget=t;hover=-1;
            factor=Math.Clamp(Math.Min(t.Width/1280f,t.Height/1080f)*.92f,.65f,2f);
            guide.App.Reset();SyncSettings();PaintMenu();
            return;
        }
        if(key!=session.Key)return;
        if(!session.ScanActive)Dismiss();
        if(!session.Press(key,Environment.TickCount64))return;
        if(session.ScanActive)BeginCheck(t);
        else Dismiss();
    }
    static void Dismiss()
    {
        scanStatus="";noticeUntil=0;pending?.Cancel();pending=null;displayed=null;session.Dismiss();
        if(settingsTarget.HasValue){settingsTarget=null;Native.ea_hide(Menu);}
        if(shown){shown=false;Native.ea_hide(Prices);}
        escape.Want(0);Native.Watch(false);
    }

    // Prices
    static Result Message(Target t,string text)=>new(t.Width,t.Height,market.League,[],text);
    static void Layer(int id,SKBitmap image,int x,int y)=>Native.ea_layer(id,image.GetPixels(),x,y,image.Width,image.Height);
    static void ChangeCurrency(Target t)
    {
        renderer.Cycle();Save();
        if(settingsTarget.HasValue){PaintMenu();return;}
        if(!shown){shown=true;escape.Want(Session.Escape);Native.Watch(true);}
        long now=Environment.TickCount64;
        session.ShowNotice(now);noticeUntil=now+1350;
        Paint(t,displayed??Message(t,""));
    }
    static void Paint(Target t,Result result)
    {
        if(!shown||!session.Visible||session.Foreground!=t){Dismiss();return;}
        if(noticeUntil>Environment.TickCount64)result=result with{Message="F6    ·    "+renderer.Mode};
        scanStatus=renderer.ScanStatus(result,DateTimeOffset.UtcNow);
        if(result.Hits.Count==0 && result.Runes.Count==0){Native.ea_hide(Prices);return;}
        using var pixels=renderer.Live(result,icons.IsCompletedSuccessfully?icons.Result:null,DateTimeOffset.UtcNow);
        Layer(Prices,pixels,0,0);
    }
    static void BeginCheck(Target t)
    {
        escape.Want(Session.Escape);Native.Watch(true);
        shown=true;pending=new();
        Refresh();
        Paint(t,Message(t,"Checking visible items…"));
        if(pending!=null)_=Analyze(t,market,pending);
    }
    static async Task Analyze(Target t,Market source,CancellationTokenSource job)
    {
        var token=job.Token;
        var calibration=renderer.Calibration;
        string? failure=null;
        try{
            var result=await Task.Run(async ()=>{
                var pixels=new byte[checked(t.Width*t.Height*4)];
                try{
                    int code=Native.Grab(t,pixels);
                    if(code!=0){failure=code==1?"Allow recording":"Capture failed";return null;}
                    await worker.WaitAsync(token).ConfigureAwait(false);
                    try{
                        var reference=await icons.ConfigureAwait(false);
                        var ocr=await engine.ConfigureAwait(false);
                        return Recognition.Scan(new Frame(t.Width,t.Height,pixels),source.ForScan(),ocr,reference,token,calibration);
                    }finally{worker.Release();}
                }finally{Array.Clear(pixels);}
            }).ConfigureAwait(false);
            Dispatch(()=>{
                if(token.IsCancellationRequested||pending!=job||market!=source)return;
                pending=null;
                if(!shown||session.Foreground!=t)return;
                if(result==null){Fail(t,failure!);return;}
                renderer.LastScan=result.Info;
                guide.Data.Observe(result.QuestLines);
                displayed=result.Reprice(source.Snapshot);
                Paint(t,displayed);
            });
        }
        catch(OperationCanceledException){}
        catch(Exception e){
            Console.Error.WriteLine(e);
            Dispatch(()=>{if(pending==job){pending=null;Fail(t,"Scan failed");}});
        }
    }
    // The scan ends but its layer stays up with the reason until Esc, a click or the usual timeout.
    static void Fail(Target t,string status)
    {
        if(!shown||session.Foreground!=t)return;
        long now=Environment.TickCount64;
        session.Dismiss();session.ShowNotice(now);
        noticeUntil=0;scanStatus=status;
        var (title,detail)=status switch{
            "Allow recording"=>("Scan needs Screen Recording","Allow Exile Assist in System Settings → Privacy & Security, then reopen it."),
            "Capture failed"=>("Couldn't see the game window","Press "+session.KeyName+" to try again."),
            _=>("Scan failed","Press "+session.KeyName+" to try again.")};
        float k=Math.Clamp(Math.Min(t.Width/1920f,t.Height/1080f),.67f,2.6f);
        using var image=renderer.Notice(k,title,detail);
        Layer(Prices,image,(t.Width-image.Width)/2,(int)(80*k));
    }

    // Settings window. The control numbers belong to GuideView and Renderer.
    static void PaintMenu()
    {
        if(settingsTarget is not Target t)return;
        using var image=renderer.Panel(factor,guide,market.League,session.KeyName,update,hover);
        Layer(Menu,image,(t.Width-image.Width)/2,(t.Height-image.Height)/2);
    }
    static void SyncSettings()
    {
        var s=guide.App;
        bool changed=false;
        // Freeze the list while the picker is open so background refresh cannot move a target.
        if(s.Page!=AppPage.Leagues)s.Choices=Leagues();
        var rates=market.Snapshot.Rates;
        if(guide.Rates!=rates){guide.Rates=rates;changed=true;}
        string state=State();
        bool busy=!refreshing.IsCompleted;
        if(s.State!=state||s.Busy!=busy||s.Conflict!=scan.Failed){s.State=state;s.Busy=busy;s.Conflict=scan.Failed;changed=true;}
        if(changed)PaintMenu();
    }
    static void Click(int x,int y,bool fast)
    {
        int id=guide.Hit(x/factor,y/factor);
        if(id<0||id==7||!settingsTarget.HasValue)return;
        if(id==6){Dismiss();return;}
        if(id is 31 or 33){ConfigureGuide(id);return;}
        if(id>=110)AppAction(id);
        else if(id>=20){guide.Click(id);guide.Data.Save(CampaignFile);if(id<=24)hover=-1;}
        else{renderer.Choose(id,fast);Save();}
        PaintMenu();
    }
    static void AppAction(int id)
    {
        var s=guide.App;
        switch(id){
            case 111:case 112:s.Reset();Switch(id==111?Session.F9:0x76);break;
            case 114:Refresh();break;
            case 118:if(s.Page==AppPage.Exit)Native.ea_quit();return;
            case >=120 and <=124:
                int i=s.Offset+id-120;
                if(s.Page!=AppPage.Leagues||i>=s.Choices.Length)return;
                ChooseLeague(s.Choices[i]);s.Reset();break;
            case 125:break;
            default:s.Navigate(id);break;
        }
        SyncSettings();
    }
}
