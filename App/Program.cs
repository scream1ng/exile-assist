using System.IO;
using System.Threading.Tasks;
using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
using Icon=System.Drawing.Icon;

namespace ExileAssist;
internal static class Program
{
    internal static readonly string Running=typeof(Program).Assembly.GetName().Version!.ToString(3);
#if PREVIEW_BUILD
    internal static readonly string DisplayVersion=Running+" beta";
#else
    internal static readonly string DisplayVersion=Running;
#endif
    [STAThread]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static int Main(string[] args)
    {
        // Older versions pass only the parent PID. Their update button should relaunch too.
        if(args is ["--finish-update",var id,..] && int.TryParse(id,out int pid))
            return Controller.Install(pid,args.Length==2 || args[2]=="restart");
        bool updated=args is ["--updated"];
        Forms.Application.SetHighDpiMode(Forms.HighDpiMode.PerMonitorV2);
        using var single=new Mutex(true,@"Local\ExileAssist.F9.Demo.01",out bool first);
        if(!first)
        {
            if(updated)return 0;
            MessageBox.Show("Exile Assist is already running. Exit the earlier copy via the gold and teal tray icon before starting version "+Running+".",
                "Exile Assist F9",MessageBoxButton.OK,MessageBoxImage.Information);
            return 0;
        }
        try
        {
            RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
            Forms.Application.EnableVisualStyles();
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            using var controller=new Controller(app,updated);
            app.DispatcherUnhandledException+=(_,e)=>{
                e.Handled=true; controller.Stop(); Fail(e.Exception); app.Shutdown(1);
            };
            app.Startup+=(_,_)=>controller.Start();
            app.Exit+=(_,_)=>controller.Stop();
            return app.Run();
        }
        catch(Exception e){Fail(e);return 1;}
        finally {single.ReleaseMutex();}
    }
    static void Fail(Exception e)
    {
        var root=e.GetBaseException();
        string msg=root.Message.Replace(Environment.NewLine," ");
        if(msg.Length>350) msg=msg.Substring(0,350);
        MessageBox.Show($"The overlay test stopped. {root.GetType().Name} (0x{root.HResult:X8})\n\n{msg}\n\nExtract the ZIP to a local folder and try again.",
            "Exile Assist F9",MessageBoxButton.OK,MessageBoxImage.Warning);
    }
}

internal sealed partial class Controller:IDisposable
{
    const int ScanID=211, DismissID=212,SettingsID=213,CurrencyID=214;
    readonly Application app;
    readonly Renderer renderer=new();
    readonly QuickMenu quick;
    readonly Session session=new();
    readonly LayerWindow layer;
    readonly Forms.NotifyIcon tray;
    readonly Forms.ContextMenuStrip menu=new();
    readonly Forms.ToolStripMenuItem status=new(){Enabled=false},keys=new("Scan key"),leagues=new("League");
    readonly DispatcherTimer pulse,refreshClock;
    readonly Binding scan,escape,settings,currency;
    bool warnedCurrency;
    long noticeUntil;
    Target? settingsTarget;
    bool warnedMenu;
    readonly Icon icon;
    readonly string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ExileAssist","F9");
    readonly SemaphoreSlim worker=new(1,1);
    readonly Task<IconIndex> icons=Task.Run(()=>new IconIndex());
    readonly Task<Ocr?> engine=Task.Run<Ocr?>(()=>{try{return new Ocr();}catch(Exception){return null;}});
    CancellationTokenSource prices=new();
    CancellationTokenSource? pending;
    Task refreshing=Task.CompletedTask;
    Market market;
    Result? displayed;
    bool stopped, mouse, shown, conflictReported, knownGame, checkTitle;
    nint last;
    long retryTitle;
    readonly bool updated;
    public Controller(Application app,bool updated)
    {
        this.app=app;this.updated=updated;
        try{
            var options=File.ReadAllLines(Path.Combine(folder,"display.txt"));
            if(options.Length is 2 or 3 && Enum.TryParse<CurrencyMode>(options[0],out var mode) && Enum.IsDefined(mode) && bool.TryParse(options[1],out bool stacks))
            { renderer.Mode=options.Length==3 && options[2]=="v2"?mode:CurrencyMode.Auto;renderer.StackTotals=stacks; }
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        try{renderer.Restore(File.ReadAllLines(Path.Combine(folder,"pricing.txt")));}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        guide=new(Coach.Load(CampaignFile));
        quick=new(renderer,()=>{SaveDisplay();guide.Data.Save(CampaignFile);},Dismiss,MenuUpdate,guide,ConfigureGuide,AppAction);

        layer=new LayerWindow(WindowMessage);

        holdTimer.Tick+=(_,_)=>PollPress();
        clearKey=new(k=>Native.Bind(layer.Handle,ClearId,k),()=>Native.UnregisterHotKey(layer.Handle,ClearId));
        pinKey=new(k=>Native.Bind(layer.Handle,PinId,k),()=>Native.UnregisterHotKey(layer.Handle,PinId));
        bar=new LayerWindow(WindowMessage);coachLayer=new LayerWindow(WindowMessage);
        act=new(k=>Native.Bind(layer.Handle,ActId,k),()=>Native.UnregisterHotKey(layer.Handle,ActId));
        done=new(k=>Native.Bind(layer.Handle,DoneId,k),()=>Native.UnregisterHotKey(layer.Handle,DoneId));
        undo=new(k=>Native.Bind(layer.Handle,UndoId,k),()=>Native.UnregisterHotKey(layer.Handle,UndoId));
        currency=new(k=>Native.Bind(layer.Handle,CurrencyID,k),()=>Native.UnregisterHotKey(layer.Handle,CurrencyID));
        settings=new(k=>Native.Bind(layer.Handle,SettingsID,k),()=>Native.UnregisterHotKey(layer.Handle,SettingsID));
        scan=new(k=>Native.Bind(layer.Handle,ScanID,k),()=>Native.UnregisterHotKey(layer.Handle,ScanID));
        escape=new(k=>Native.Bind(layer.Handle,DismissID,k),()=>Native.UnregisterHotKey(layer.Handle,DismissID));
        string league=Feeds.DefaultLeague;
        if(updated){
            string? saved=Environment.GetEnvironmentVariable("EXILE_ASSIST_RESUME_LEAGUE");
            if(!string.IsNullOrEmpty(saved) && Feeds.ValidLeague(saved))league=saved;
            if(int.TryParse(Environment.GetEnvironmentVariable("EXILE_ASSIST_RESUME_KEY"),out int key)
                && key is Session.F9 or 0x76)session.Configure(key);
        }
        market=CreateMarket(league);
        using var source=typeof(Controller).Assembly.GetManifestResourceStream("Tray.ico")??throw new InvalidOperationException("Missing tray icon.");
        using var loaded=new Icon(source,32,32);
        icon=(Icon)loaded.Clone();
        tray=new Forms.NotifyIcon {Icon=icon,ContextMenuStrip=menu,Text="Exile Assist "+Program.Running+" · F9"};
        menu.Renderer=new TrayStyle();
        menu.ShowImageMargin=false;menu.ShowCheckMargin=true;
        menu.Items.Add(new Forms.ToolStripMenuItem("Exile Assist   v"+Program.DisplayVersion+"      F3 in game"){Enabled=false});
        menu.Items.Add(status);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(leagues);
        foreach(int k in new[]{Session.F9,0x76})
            keys.DropDownItems.Add(new Forms.ToolStripMenuItem("F"+(k-0x6f)+(k==Session.F9?"   (default)":""),null,
                (_,_)=>Dispatch(()=>Switch(k))){Tag=k});
        menu.Items.Add(keys);
        menu.Items.Add(new Forms.ToolStripMenuItem("Help with F9 conflicts",null,(_,_)=>Dispatch(Warning)));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Refresh poe.ninja prices",null,(_,_)=>Dispatch(Refresh)));
        AddUpdater();
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Exit Exile Assist",null,(_,_)=>Dispatch(()=>app.Shutdown())));
        void Style(Forms.ToolStrip list){
            list.Renderer=menu.Renderer;
            foreach(Forms.ToolStripItem item in list.Items)
                if(item is Forms.ToolStripMenuItem)item.Padding=new Forms.Padding(5,5,7,5);
        }
        Style(menu);Style(keys.DropDown);
        menu.Opening+=(_,_)=>{
            leagues.Text="League   ·   "+market.League;
            foreach(Forms.ToolStripItem o in leagues.DropDownItems.Cast<Forms.ToolStripItem>().ToArray())o.Dispose();
            leagues.DropDownItems.Clear();
            foreach(string league in Leagues())
                leagues.DropDownItems.Add(new Forms.ToolStripMenuItem(league,null,(_,_)=>Dispatch(()=>ChooseLeague(league))){Checked=league==market.League});
            Style(leagues.DropDown);
            status.Text=State();
            keys.Text="Scan key   ·   "+session.KeyName;
            foreach(Forms.ToolStripMenuItem x in keys.DropDownItems)x.Checked=(int)x.Tag! ==session.Key;
        };
        tray.MouseClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Left)Dispatch(()=>Tip(market.League,State()));};
        pulse=new(DispatcherPriority.Input,app.Dispatcher){Interval=TimeSpan.FromMilliseconds(100)};
        pulse.Tick+=(_,_)=>Watch();
        refreshClock=new(DispatcherPriority.Background,app.Dispatcher){Interval=TimeSpan.FromMinutes(30)};
        refreshClock.Tick+=(_,_)=>Refresh();
    }
    string State()=>market.Status+" · "+market.Snapshot.Items.Length+" entries"+(refreshing.IsCompleted?"":" · checking");
    Market CreateMarket(string league)
    {
        var value=new Market(folder,league);
        value.Changed+=()=>Dispatch(()=>{
            if(market!=value)return;
            if(settingsTarget.HasValue)SyncSettings();
            if(displayed==null || !shown || session.Foreground is not Target t)return;
            var next=displayed.Reprice(value.Snapshot);
            if(!ReferenceEquals(next,displayed)){displayed=next;Paint(t,displayed);}
        });
        return value;
    }
    string[] Leagues()=>market.Choices.Prepend(market.League).Distinct().ToArray();
    void SyncSettings()
    {
        var s=guide.App;
        // Freeze the list while the picker is open so background refresh cannot move a target.
        if(s.Page!=AppPage.Leagues)s.Choices=Leagues();
        var rates=market.Snapshot.Rates;
        if(guide.Rates!=rates){guide.Rates=rates;quick.Invalidate();}
        var state=State();
        bool busy=!refreshing.IsCompleted;
        if(s.State!=state || s.Auto!=auto.Checked || s.Busy!=busy || s.Conflict!=scan.Failed){
            s.State=state;s.Auto=auto.Checked;s.Busy=busy;s.Conflict=scan.Failed;
            quick.Invalidate();
        }
    }
    void AppAction(int id)
    {
        var s=guide.App;
        switch(id){
            case 111:case 112:
                s.Reset();Switch(id==111?Session.F9:0x76);break;
            case 114:Refresh();break;
            case 118:if(s.Page==AppPage.Exit)Dispatch(()=>app.Shutdown());return;
            case >=120 and <=124:
                int i=s.Offset+id-120;
                if(s.Page!=AppPage.Leagues||i>=s.Choices.Length)return;
                ChooseLeague(s.Choices[i]);s.Reset();break;
            case 125:SetAutomatic(!auto.Checked);break;
            default:s.Navigate(id);break;
        }
        quick.SetSource(market.League,session.KeyName);
        SyncSettings();
    }
    void ChooseLeague(string league)
    {
        if(league==market.League)return;
        if(!settingsTarget.HasValue)Dismiss();
        prices.Cancel();market.Dispose();prices.Dispose();
        prices=new();market=CreateMarket(league);refreshing=Task.CompletedTask;Refresh();
        if(!settingsTarget.HasValue)Tip("League changed",league+" · hover a named item and press "+session.KeyName+".");
    }
    void Refresh()
    {
        if(stopped || !refreshing.IsCompleted)return;
        var value=market;var token=prices.Token;
        refreshing=Task.Run(async ()=>{
            try{await value.Refresh(token).ConfigureAwait(false);}
            catch(OperationCanceledException){}
            catch(Exception){if(!token.IsCancellationRequested)Dispatch(()=>Tip("Market update unavailable","Using saved prices where available.",true));}
        });
    }
    void Dispatch(Action action)
    {
        if(!app.Dispatcher.HasShutdownStarted)app.Dispatcher.BeginInvoke(()=>{if(!stopped)action();},DispatcherPriority.Normal);
    }
    public void Start()
    {
        tray.Visible=true;SaveDisplay();Watch();pulse.Start();Refresh();refreshClock.Start();updateTimer.Start();
        if(!File.Exists(OptOut))CheckRelease(false);
        if(updated && !conflictReported)Tip("Updated to v"+Program.Running,"Exile Assist restarted. The menu key is now F3 instead of F8, so the game can use F8 for screenshots.");
        else if(!conflictReported)Tip("Exile Assist "+Program.Running+" · "+market.League,
            "Close Exiled Exchange 2 if F9 runs /exit. Hover an item in PoE 2 and press F9 once. F3 opens settings. F6 changes currency.");
    }
    void Tip(string title,string message,bool warn=false)=>tray.ShowBalloonTip(6500,title,message,warn?Forms.ToolTipIcon.Warning:Forms.ToolTipIcon.Info);
    static void Warning()=>MessageBox.Show(
        "Exiled Exchange 2 can send /exit on F9. Close it or rebind that command before testing. Other tools may also listen for F9. You can choose one different scan key in this tray menu.",
        "Exile Assist · Check F9 first",MessageBoxButton.OK,MessageBoxImage.Warning);
    void Switch(int key)
    {
        if(!settingsTarget.HasValue)Dismiss();
        scan.Want(0);session.Configure(key);conflictReported=false;Watch();
    }
    void SaveDisplay()
    {
            try{Directory.CreateDirectory(folder);File.WriteAllLines(Path.Combine(folder,"display.txt"),[renderer.Mode.ToString(),renderer.StackTotals.ToString(),"v2"]);
                File.WriteAllLines(Path.Combine(folder,"pricing.txt"),renderer.Preferences());}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){Tip("Settings","Saved for this session only.",true);}
    }
    void ChangeCurrency(Target target)
    {
        renderer.Cycle();
        SaveDisplay();
        if(settingsTarget.HasValue){quick.Invalidate();return;}
        if(!shown)
        {
            shown=true;
            escape.Want(Session.Escape);
            mouse=Native.MouseDismissal(layer.Handle);
        }
        session.ShowNotice(Environment.TickCount64);
        noticeUntil=Environment.TickCount64+1350;
        Paint(target,displayed??new Result(target.Width,target.Height,market.League,[]));
    }
    void Watch()
    {
        if(stopped||dialog)return;
        long now=Environment.TickCount64;
        nint win=Native.GetForegroundWindow();
        if(last!=win){last=win;knownGame=false;checkTitle=true;retryTitle=now+1000;}
        if(win!=0 && (checkTitle || now>=retryTitle))
        {
            knownGame=Native.IsGame(win);checkTitle=false;retryTitle=now+1000;
        }
        var active=win!=0 && knownGame?Native.Bounds(win):null;
        session.Focus(active,now);
        if(shown && !session.Visible || settingsTarget.HasValue && settingsTarget!=active)Dismiss();
        currency.Want(active.HasValue?0x75:0);
        if(currency.Failed && !warnedCurrency){warnedCurrency=true;Tip("F6 unavailable","Another app has reserved F6. Use F3 to change currency.",true);}
        if(shown && noticeUntil>0 && now>=noticeUntil && active is Target current)
        {
            noticeUntil=0;
            if(displayed!=null)Paint(current,displayed);
            else if(pending==null)Dismiss();
            else Paint(current,new Result(current.Width,current.Height,market.League,[],"Checking visible items…"));
        }
        settings.Want(active.HasValue?0x72:0);
        if(settings.Failed && !warnedMenu){warnedMenu=true;Tip("F3 unavailable","Another app has reserved F3. F9 remains separate.",true);}
        scan.Want(session.Foreground.HasValue?session.Key:0);
        if(scan.Failed && !conflictReported)
        {
            conflictReported=true;
            Tip("Scan key unavailable",session.KeyName+" is in use. Close other price checkers or choose Scan key in the tray.",true);
        }
        if(settingsTarget.HasValue && guide.Tab==5)SyncSettings();
        PinFocus(active,now);TickGuide(active,now);
        string state=scan.Failed?"key busy":active.HasValue?"in game":"waiting for game";
        string label="Exile Assist "+Program.Running+" · "+session.KeyName+" · "+state;
        if(tray.Text!=label)tray.Text=label;
    }
    nint WindowMessage(nint hwnd,int msg,nint wp,nint lp,ref bool handled)
    {
        if(stopped)return 0;
        if(msg==Native.HitTest){handled=true;return -1;}
        if(msg==Native.MouseActivate){handled=true;return 3;}
        if(msg==Native.WMInput && mouse && (shown || settingsTarget.HasValue) && !quick.UnderPointer && Native.ClickOrScroll(lp)){Dismiss();return 0;}
        if(msg!=Native.HotKey)return 0;
        handled=true;
        nint before=session.Foreground?.Window??0;Watch();
        if(session.Foreground is not Target target || before!=target.Window)return 0;
        int key=(int)((lp.ToInt64()>>16)&0xffff);
        if(wp==PinId && key==0x79 && pinKey.Active==key){AddPin(target);return 0;}
        if(wp==ClearId && key==0x7A && clearKey.Active==key){BeginPress(target);return 0;}
        if(wp==DismissID && key==Session.Escape){Dismiss();return 0;}
        if(wp==CurrencyID && key==0x75 && currency.Active==key){ChangeCurrency(target);return 0;}
        if(wp==DoneId && key==0x73 && done.Active==key){if(guide.Data.Finish(Environment.TickCount64))guide.Data.Save(CampaignFile);return 0;}
        if(wp==UndoId && key==0x71 && undo.Active==key){if(guide.Data.Undo(Environment.TickCount64))guide.Data.Save(CampaignFile);return 0;}
        bool checklist=wp==ActId && key==0x74 && act.Active==key;
        if(checklist || wp==SettingsID && key==0x72 && settings.Active==key)
        {
            bool closing=settingsTarget.HasValue && (guide.Tab==4)==checklist;
            guide.Tab=checklist?4:0;if(checklist){guide.Follow();int warn=guide.Data.WarningAct();if(warn>0)guide.Review(warn);}
            collapse=Environment.TickCount64+10000;
            Dismiss();
            if(!closing && Capture.Current(target))
            {
                escape.Want(Session.Escape);
                mouse=Native.MouseDismissal(layer.Handle);
                settingsTarget=target;
                guide.App.Reset();SyncSettings();
                quick.Present(target,market.League,session.KeyName);
            }
            return 0;
        }
        if(wp!=ScanID || key!=scan.Active || key!=session.Key)return 0;
        if(!session.ScanActive)Dismiss();
        if(!session.Press(key,Environment.TickCount64))return 0;
        if(session.ScanActive)BeginCheck(target);
        else Dismiss();
        return 0;
    }
    void Paint(Target t,Result result)
    {
        if(!shown||!session.Visible||session.Foreground!=t||!Capture.Current(t)){Dismiss();return;}
        if(noticeUntil>Environment.TickCount64)result=result with{Message="F6    ·    "+renderer.Mode};
        scanStatus=renderer.ScanStatus(result,DateTimeOffset.UtcNow);
        using var pixels=renderer.Live(result,icons.IsCompletedSuccessfully?icons.Result:null,DateTimeOffset.UtcNow);
        var frame=Frames.Copy(pixels);
        if(!Capture.Current(t)){Dismiss();return;}
        layer.Paint(t,frame);

    }
    void BeginCheck(Target t)
    {
        escape.Want(Session.Escape);
        if(escape.Failed || !(mouse=Native.MouseDismissal(layer.Handle)))
        {Dismiss();Tip("Dismissal unavailable","Close other overlays using Esc and try again.",true);return;}
        shown=true;pulse.Interval=TimeSpan.FromMilliseconds(40);
        Frame? frame;
        try{HideHud();frame=Capture.Once(t);}
        catch(Exception){Paint(t,new(t.Width,t.Height,market.League,[],"Capture failed. Use Windowed Fullscreen."));return;}
        if(frame==null){Dismiss();return;}
        pending=new();
        Refresh();
        Paint(t,new(t.Width,t.Height,market.League,[],"Checking visible items…"));
        if(pending!=null)_=Analyze(t,frame,market,pending);
    }
    async Task Analyze(Target t,Frame frame,Market source,CancellationTokenSource job)
    {
        var token=job.Token;
        var calibration=renderer.Calibration;
        try
        {
            var result=await Task.Run(async ()=>{
                await worker.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    var reference=await icons.ConfigureAwait(false);
                    var ocr=await engine.ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    return Recognition.Scan(frame,source.ForScan(),ocr,reference,token,calibration);
                }
                finally{worker.Release();}
            });
            Dispatch(()=>{
                if(token.IsCancellationRequested || pending!=job || market!=source)return;
                Watch();
                if(!shown || pending!=job || session.Foreground!=t)return;
                renderer.LastScan=result.Info;
                guide.Data.Observe(result.QuestLines);
                displayed=result.Reprice(source.Snapshot);
                Paint(t,displayed);
            });
        }
        catch(OperationCanceledException){}
        catch(Exception)
        {
            Dispatch(()=>{if(pending==job)Paint(t,new(t.Width,t.Height,source.League,[],"Could not read items. Check the extracted files and retry."));});
        }
        finally
        {
            Array.Clear(frame.Pixels);
            Dispatch(()=>{if(pending==job)pending=null;job.Dispose();});
        }
    }
    void Dismiss()
    {
        scanStatus="";noticeUntil=0;settingsTarget=null;quick.Hide();pending?.Cancel();pending=null;displayed=null;session.Dismiss();
        if(shown){shown=false;layer.ClearFrame();}
        pulse.Interval=TimeSpan.FromMilliseconds(100);escape.Want(0);
        if(mouse){Native.MouseDismissal(0);mouse=false;}
    }
    public void Stop()
    {
        if(stopped)return;
        stopped=true;clearKey.Want(0);pinKey.Want(0);ClearPin();act.Want(0);HideHud();FinishUpdate();refreshClock.Stop();prices.Cancel();pulse.Stop();currency.Want(0);settings.Want(0);scan.Want(0);
        Dismiss();tray.Visible=false;
    }
    public void Dispose()
    {
        Stop();quick.Dispose();market.Dispose();prices.Dispose();tray.Dispose();menu.Dispose();icon.Dispose();renderer.Dispose();
        if(worker.Wait(0)){if(engine.IsCompletedSuccessfully)engine.Result?.Dispose();worker.Release();}
    }
}
