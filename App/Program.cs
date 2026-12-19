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
        quick=new(renderer,SaveDisplay,Dismiss,MenuUpdate);

        layer=new LayerWindow(WindowMessage);
        currency=new(k=>Native.Bind(layer.Handle,CurrencyID,k),()=>Native.UnregisterHotKey(layer.Handle,CurrencyID));
        settings=new(k=>Native.Bind(layer.Handle,SettingsID,k),()=>Native.UnregisterHotKey(layer.Handle,SettingsID));
        scan=new(k=>Native.Bind(layer.Handle,ScanID,k),()=>Native.UnregisterHotKey(layer.Handle,ScanID));
        escape=new(k=>Native.Bind(layer.Handle,DismissID,k),()=>Native.UnregisterHotKey(layer.Handle,DismissID));
        string league=Feeds.DefaultLeague;
        if(updated){
            string? saved=Environment.GetEnvironmentVariable("EXILE_ASSIST_RESUME_LEAGUE");
            if(!string.IsNullOrEmpty(saved) && Feeds.ValidLeague(saved))league=saved;
            if(int.TryParse(Environment.GetEnvironmentVariable("EXILE_ASSIST_RESUME_KEY"),out int key)
                && key is Session.F9 or 0x76 or 0x79)session.Configure(key);
        }
        market=CreateMarket(league);
        using var source=typeof(Controller).Assembly.GetManifestResourceStream("Tray.ico")??throw new InvalidOperationException("Missing tray icon.");
        using var loaded=new Icon(source,32,32);
        icon=(Icon)loaded.Clone();
        tray=new Forms.NotifyIcon {Icon=icon,ContextMenuStrip=menu,Text="Exile Assist "+Program.Running+" · F9"};
        menu.ShowImageMargin=false;menu.ShowCheckMargin=true;
        menu.Items.Add(new Forms.ToolStripMenuItem("Exile Assist "+Program.Running+"  ·  poe.ninja  ·  F6 currency  ·  F8 settings"){Enabled=false});
        menu.Items.Add(status);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(leagues);
        foreach(int k in new[]{Session.F9,0x76,0x79})
            keys.DropDownItems.Add(new Forms.ToolStripMenuItem("F"+(k-0x6f)+(k==Session.F9?"   (default)":""),null,
                (_,_)=>Dispatch(()=>Switch(k))){Tag=k});
        menu.Items.Add(keys);
        AddUpdater();
        menu.Items.Add(new Forms.ToolStripMenuItem("Check price cache",null,(_,_)=>Dispatch(Refresh)));
        menu.Items.Add(new Forms.ToolStripMenuItem("F9 conflict warning",null,(_,_)=>Dispatch(Warning)));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Exit Exile Assist",null,(_,_)=>Dispatch(()=>app.Shutdown())));
        menu.Opening+=(_,_)=>{
            leagues.Text="League   ·   "+market.League;
            foreach(Forms.ToolStripItem o in leagues.DropDownItems.Cast<Forms.ToolStripItem>().ToArray())o.Dispose();
            leagues.DropDownItems.Clear();
            foreach(string league in market.Choices.Prepend(market.League).Distinct())
                leagues.DropDownItems.Add(new Forms.ToolStripMenuItem(league,null,(_,_)=>Dispatch(()=>ChooseLeague(league))){Checked=league==market.League});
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
            if(market!=value || displayed==null || !shown || session.Foreground is not Target t)return;
            var next=displayed.Reprice(value.Snapshot);
            if(!ReferenceEquals(next,displayed)){displayed=next;Paint(t,displayed);}
        });
        return value;
    }
    void ChooseLeague(string league)
    {
        if(league==market.League)return;
        Dismiss();prices.Cancel();market.Dispose();prices.Dispose();
        prices=new();market=CreateMarket(league);refreshing=Task.CompletedTask;Refresh();
        Tip("League changed",league+" · hover a named item and press "+session.KeyName+".");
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
        if(updated && !conflictReported)Tip("Updated to v"+Program.Running,"Exile Assist restarted. Press F8 in game to see the installed version.");
        else if(!conflictReported)Tip("Exile Assist "+Program.Running+" · "+market.League,
            "Close Exiled Exchange 2 if F9 runs /exit. Hover an item in PoE 2 and press F9 once. F8 opens settings. F6 changes currency.");
    }
    void Tip(string title,string message,bool warn=false)=>tray.ShowBalloonTip(6500,title,message,warn?Forms.ToolTipIcon.Warning:Forms.ToolTipIcon.Info);
    static void Warning()=>MessageBox.Show(
        "Exiled Exchange 2 can send /exit on F9. Close it or rebind that command before testing. Other tools may also listen for F9. You can choose one different scan key in this tray menu.",
        "Exile Assist · Check F9 first",MessageBoxButton.OK,MessageBoxImage.Warning);
    void Switch(int key)
    {
        Dismiss();scan.Want(0);session.Configure(key);conflictReported=false;Watch();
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
        session.Press(session.Key,Environment.TickCount64);
        noticeUntil=Environment.TickCount64+1350;
        Paint(target,displayed??new Result(target.Width,target.Height,market.League,[]));
    }
    void Watch()
    {
        if(stopped)return;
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
        if(currency.Failed && !warnedCurrency){warnedCurrency=true;Tip("F6 unavailable","Another app has reserved F6. Use F8 to change currency.",true);}
        if(shown && noticeUntil>0 && now>=noticeUntil && active is Target current)
        {
            noticeUntil=0;
            if(displayed!=null)Paint(current,displayed);
            else if(pending==null)Dismiss();
            else Paint(current,new Result(current.Width,current.Height,market.League,[],"Checking visible items…"));
        }
        settings.Want(active.HasValue?0x77:0);
        if(settings.Failed && !warnedMenu){warnedMenu=true;Tip("F8 unavailable","Another app has reserved F8. F9 remains separate.",true);}
        scan.Want(session.Foreground.HasValue?session.Key:0);
        if(scan.Failed && !conflictReported)
        {
            conflictReported=true;
            Tip("Scan key unavailable",session.KeyName+" is in use. Close other price checkers or choose Scan key in the tray.",true);
        }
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
        if(wp==DismissID && key==Session.Escape){Dismiss();return 0;}
        if(wp==CurrencyID && key==0x75 && currency.Active==key){ChangeCurrency(target);return 0;}
        if(wp==SettingsID && key==0x77 && settings.Active==key)
        {
            bool closing=settingsTarget.HasValue;
            Dismiss();
            if(!closing && Capture.Current(target))
            {
                escape.Want(Session.Escape);
                mouse=Native.MouseDismissal(layer.Handle);
                settingsTarget=target;
                quick.Present(target,market.League,session.KeyName);
            }
            return 0;
        }
        if(wp!=ScanID || key!=scan.Active || key!=session.Key)return 0;
        Dismiss();
        if(session.Press(key,Environment.TickCount64))BeginCheck(target);
        return 0;
    }
    void Paint(Target t,Result result)
    {
        if(!shown||!session.Visible||session.Foreground!=t||!Capture.Current(t)){Dismiss();return;}
        if(noticeUntil>Environment.TickCount64)result=result with{Message="F6    ·    "+renderer.Mode};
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
        try{frame=Capture.Once(t);}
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
        noticeUntil=0;settingsTarget=null;quick.Hide();pending?.Cancel();pending=null;displayed=null;session.Dismiss();
        if(shown){shown=false;layer.ClearFrame();}
        pulse.Interval=TimeSpan.FromMilliseconds(100);escape.Want(0);
        if(mouse){Native.MouseDismissal(0);mouse=false;}
    }
    public void Stop()
    {
        if(stopped)return;
        stopped=true;FinishUpdate();refreshClock.Stop();prices.Cancel();pulse.Stop();currency.Want(0);settings.Want(0);scan.Want(0);
        Dismiss();tray.Visible=false;
    }
    public void Dispose()
    {
        Stop();quick.Dispose();market.Dispose();prices.Dispose();tray.Dispose();menu.Dispose();icon.Dispose();renderer.Dispose();
        if(worker.Wait(0)){if(engine.IsCompletedSuccessfully)engine.Result?.Dispose();worker.Release();}
    }
}
