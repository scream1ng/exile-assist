using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
namespace ExileAssist;

internal sealed partial class Controller
{
    readonly DispatcherTimer updateTimer=new(){Interval=TimeSpan.FromHours(6)};
    readonly Forms.ToolStripMenuItem checkUpdate=new("Check for app updates");
    readonly CancellationTokenSource downloads=new();
    string? staged;
    bool checking,restartRequested;
    readonly DispatcherTimer restartTimer=new(){Interval=TimeSpan.FromSeconds(5)};
    void RestartForUpdate()
    {
        if(stopped || staged==null || app.Dispatcher.HasShutdownStarted)return;
        restartRequested=true;
        app.Shutdown();
    }
    string OptOut=>Path.Combine(folder,"no-auto-update");
    string previousVersion="";
    void ShowPhase(UpdatePhase phase,string detail="")=>
        quick.ShowUpdate(new(Program.DisplayVersion,phase,detail,previousVersion));
    void MenuUpdate()
    {
        if(staged!=null){RestartForUpdate();return;}
        CheckRelease(true);
    }
    readonly Forms.ToolStripMenuItem auto=new("Automatic app updates"){CheckOnClick=true};
    void SetAutomatic(bool enabled)
    {
        try{
            Directory.CreateDirectory(folder);
            if(enabled)File.Delete(OptOut);
            else File.WriteAllText(OptOut,"off");
            auto.Checked=enabled;
            if(enabled)CheckRelease(false);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){
            auto.Checked=!File.Exists(OptOut);
            Tip("Update settings","Could not save the change.",true);
        }
    }
    void AddUpdater()
    {
        restartTimer.Tick+=(_,_)=>{
            if(UpdateView.CanRestart(shown,pending!=null,menu.Visible))RestartForUpdate();
        };
        // The installer keeps the previous binary next to the running copy.
        try{
            var info=FileVersionInfo.GetVersionInfo(Path.Combine(AppContext.BaseDirectory,ReleaseAsset.Exe+".previous"));
            var prior=new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart);
            if(prior<Version.Parse(Program.Running))previousVersion=prior.ToString(3);
        }catch(Exception){}
        ShowPhase(UpdatePhase.Idle);
        // Clean up only completed staging directories marked by this updater.
        string[] folders;
        try{folders=Directory.GetDirectories(AppContext.BaseDirectory,".update-*");}catch(Exception){folders=[];}
        foreach(var path in folders){
            if(!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path),@"^\.update-[a-f0-9]{32}$") || !File.Exists(Path.Combine(path,"done")))continue;
            try{
                foreach(string name in new[]{"OCR/tesseract55.dll","OCR/leptonica-1.87.0.dll",ReleaseAsset.Exe,"done"})File.Delete(Path.Combine(path,name));
                Directory.Delete(Path.Combine(path,"OCR"));Directory.Delete(path);
            }catch(Exception){}
        }
        auto.Checked=!File.Exists(OptOut);
        auto.Click+=(_,_)=>SetAutomatic(auto.Checked);
        checkUpdate.Click+=(_,_)=>CheckRelease(true);
        menu.Items.Add(auto);menu.Items.Add(checkUpdate);
        updateTimer.Tick+=(_,_)=>{if(auto.Checked)CheckRelease(false);};
    }
    async void CheckRelease(bool manual)
    {
        if(checking||staged!=null||stopped)return;
        checking=true;checkUpdate.Enabled=false;checkUpdate.Text="Checking GitHub…";
        ShowPhase(UpdatePhase.Checking);
        var ct=downloads.Token;
        try{
            var current=typeof(Controller).Assembly.GetName().Version!;
#if PREVIEW_BUILD
            // Accept the matching stable patch, never a lower patch.
            current=current.Build>0?new Version(current.Major,current.Minor,current.Build-1):new Version(current.Major,current.Minor);
#endif
            using var http=new HttpClient(new HttpClientHandler{UseCookies=false}){Timeout=TimeSpan.FromMinutes(6),MaxResponseContentBufferSize=200_000_000};
            http.DefaultRequestHeaders.UserAgent.ParseAdd("ExileAssist/"+Program.Running);
            var json=await http.GetStringAsync(ReleaseAsset.Latest,ct);
            if(stopped)return;
            var release=ReleaseAsset.Read(json,current);
            if(release==null){
                ShowPhase(UpdatePhase.Current,DateTime.Now.ToString("HH:mm"));
                if(manual)Tip("Exile Assist","No newer stable release available.");
                return;
            }
            ShowPhase(UpdatePhase.Downloading,release.Version.ToString());
            checkUpdate.Text="Downloading "+release.Version+"…";
            string dir=Path.Combine(AppContext.BaseDirectory,".update-"+Guid.NewGuid().ToString("N"));
            await Task.Run(async ()=>{
                try{
                    using var data=await http.GetStreamAsync(release.Url,ct);
                    Directory.CreateDirectory(dir);
                    using var archive=new FileStream(Path.Combine(dir,"release.zip"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose);
                    byte[] buffer=new byte[65536];
                    int n;
                    while((n=await data.ReadAsync(buffer,ct))>0){
                        if(archive.Length+n>release.Size)throw new InvalidDataException();
                        archive.Write(buffer,0,n);
                    }
                    release.Extract(archive,dir);
                    var info=FileVersionInfo.GetVersionInfo(Path.Combine(dir,ReleaseAsset.Exe));
                    if(new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart)!=release.Version)throw new InvalidDataException();
                    ct.ThrowIfCancellationRequested();
                }catch{if(Directory.Exists(dir))Directory.Delete(dir,true);throw;}
            },ct);
            if(stopped)return;
            staged=dir;
            ShowPhase(UpdatePhase.Ready,release.Version.ToString());
            checkUpdate.Text="Restarting for "+release.Version;
            restartTimer.Start();
            Tip("Update ready","Exile Assist will restart automatically to install "+release.Version+" once your scan clears.");
        }catch(OperationCanceledException)when(ct.IsCancellationRequested){}
        catch(Exception){if(!stopped){ShowPhase(UpdatePhase.Failed);checkUpdate.Text="Update unavailable · retry";if(manual)Tip("Update unavailable","Check GitHub Releases and ensure the extracted folder is writable.",true);}}
        finally{checking=false;checkUpdate.Enabled=staged==null;if(checkUpdate.Text?.EndsWith("…")==true)checkUpdate.Text="Check for app updates";}
    }
    void FinishUpdate()
    {
        restartTimer.Stop();updateTimer.Stop();downloads.Cancel();
        if(staged==null)return;
        try{
            var start=new ProcessStartInfo(Path.Combine(staged,ReleaseAsset.Exe)){
                UseShellExecute=false,WorkingDirectory=AppContext.BaseDirectory,
                ArgumentList={"--finish-update",Environment.ProcessId.ToString(),restartRequested?"restart":"stay-closed"}};
            start.Environment["EXILE_ASSIST_RESUME_LEAGUE"]=market.League;
            start.Environment["EXILE_ASSIST_RESUME_KEY"]=session.Key.ToString();
            using var helper=Process.Start(start)??throw new InvalidOperationException();
        }catch(Exception){System.Windows.MessageBox.Show("Could not apply the update. Download the latest ZIP from GitHub Releases.");}
    }
    internal static int Install(int pid,bool restart)
    {
        string source=Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        if(!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(source),@"^\.update-[a-f0-9]{32}$"))return 1;
        string root=Directory.GetParent(source)!.FullName;
        var changed=new System.Collections.Generic.Stack<string>();
        try{
            try{using var previous=Process.GetProcessById(pid);if(!previous.WaitForExit(30000))return 1;}catch(ArgumentException){}
            foreach(string name in new[]{"OCR/tesseract55.dll","OCR/leptonica-1.87.0.dll",ReleaseAsset.Exe}){
                var target=Path.Combine(root,name);
                var temp=Path.Combine(source,Path.GetFileName(name)+".new");
                File.Copy(Path.Combine(source,name),temp);
                File.Replace(temp,target,target+".previous",true);
                changed.Push(target);
            }
            try{File.WriteAllText(Path.Combine(source,"done"),"");}catch(Exception){}
        }catch(Exception){
            while(changed.TryPop(out var path))try{File.Move(path+".previous",path,true);}catch(Exception){}
            System.Windows.MessageBox.Show("Could not install Exile Assist. Extract the latest GitHub release to a new folder.");
            return 1;
        }
        // A launch failure must never roll back a successful installation.
        if(!restart)return 0;
        try{
            using var next=Process.Start(new ProcessStartInfo(Path.Combine(root,ReleaseAsset.Exe)){
                UseShellExecute=false,WorkingDirectory=root,ArgumentList={"--updated"}
            })??throw new InvalidOperationException();
            return 0;
        }catch(Exception){
            System.Windows.MessageBox.Show("Update installed. Open ExileAssist-F9.exe from your original folder to continue.");
            return 2;
        }
    }
}
