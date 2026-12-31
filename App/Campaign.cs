using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;
namespace ExileAssist;

internal sealed partial class Controller
{
    const int ActId=215,DoneId=218,UndoId=219;
    readonly Binding act,done,undo;
    readonly LayerWindow bar,coachLayer;
    readonly GuideView guide;
    string CampaignFile=>Path.Combine(folder,"campaign-080.json");
    LogReader reader=new();
    bool reading,dialog,actWarned;
    long nextRead,collapse;
    string hudKey="";
    nint gameWindow;
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    static string Locate(nint handle)
    {
        try{
            GetWindowThreadProcessId(handle,out uint pid);
            using var p=Process.GetProcessById((int)pid);
            if(p.MainModule?.FileName is string exe && Path.GetDirectoryName(exe) is string dir){
                string log=Path.Combine(dir,"logs","Client.txt");
                if(File.Exists(log))return log;
            }
        }catch(Exception){}
        foreach(string root in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86}.Select(Environment.GetFolderPath))
          foreach(string sub in new[]{@"Steam\steamapps\common\Path of Exile 2",@"Grinding Gear Games\Path of Exile 2"}){
            string log=Path.Combine(root,sub,"logs","Client.txt");
            if(File.Exists(log))return log;
          }
        return "";
    }
    void Poll(Target t)
    {
        reading=true;
        var d=guide.Data;var src=reader;string path=d.ManualPath!=""?d.ManualPath:guide.Path,name=d.Profile;
        _=Task.Run(()=>{
            try{
                if(path=="")path=Locate(t.Window);
                var batch=src.Tail(path,name);
                Dispatch(()=>{
                    if(reader!=src || !d.Enabled)return;
                    int rev=d.Revision;
                    bool refresh=d.Log!=batch.Status || guide.Path!=path;
                    guide.Path=path;d.Log=batch.Status;
                    if(batch.Candidate!="")d.Candidate=batch.Candidate;
                    if(batch.Level>0 && d.P.Level!=batch.Level){d.P.Level=batch.Level;d.Revision++;}
                    foreach(string zone in batch.Claims??[])d.Claim(zone==""?d.Zone:zone);
                    if(batch.Zone!=null){
                        string old=d.Zone;d.Enter(batch.Zone);
                        if(pinTask!=null && old!="" && old!=d.Zone)ClearPin();
                    }
                    if(d.Revision!=rev){d.Save(CampaignFile);refresh=true;}
                    if(refresh && quick.Visible)quick.Invalidate();
                });
            }catch(Exception){Dispatch(()=>d.Log="Log read failed");}
            finally{Dispatch(()=>reading=false);}
        });
    }
    void ResetReader()
    {
        reader=new();guide.Path="";nextRead=0;guide.Data.Log="Waiting for log";
    }
    void ConfigureGuide(int id)
    {
        var d=guide.Data;
        Dismiss();dialog=true;
        try{
            if(id==33){
                using var file=new Forms.OpenFileDialog{Title="Select Path of Exile 2 / logs / Client.txt",Filter="Game log|Client.txt;KakaoClient.txt",RestoreDirectory=true};
                if(file.ShowDialog()==Forms.DialogResult.OK){d.ManualPath=file.FileName;ResetReader();}
            }else{
                using var f=new Forms.Form{Text="Exile Assist   /   Campaign profile",TopMost=true,StartPosition=Forms.FormStartPosition.CenterScreen,
                    ClientSize=new System.Drawing.Size(410,166),FormBorderStyle=Forms.FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false};
                var name=new Forms.ComboBox{Left=18,Top=49,Width=370,MaxLength=40};
                foreach(var entry in d.Saves.Keys)name.Items.Add(entry);
                if(d.Candidate!=""&&!name.Items.Contains(d.Candidate))name.Items.Add(d.Candidate);
                name.Text=d.Profile;
                var ok=new Forms.Button{Text="Use profile",Left=264,Top=119,Width=124,Height=32,DialogResult=Forms.DialogResult.OK};
                var reset=new Forms.Button{Text="Auto-find log",Left=18,Top=119,Width=122,Height=32,DialogResult=Forms.DialogResult.Retry};
                f.Controls.AddRange([name,new Forms.Label{Text="Select a save or enter your exact character name",Top=18,Left=18,AutoSize=true},
                    new Forms.Label{Text=d.Candidate==""?"Guest works without a character name.":"Recent level-up (may be a party member)   "+d.Candidate,Top=84,Left=18,Width=380},ok,reset]);
                f.AcceptButton=ok;
                var result=f.ShowDialog();
                if(result==Forms.DialogResult.OK){d.Select(name.Text);ResetReader();}
                if(result==Forms.DialogResult.Retry){d.ManualPath="";ResetReader();}
            }
            d.Save(CampaignFile);
        }finally{dialog=false;}
    }
    long nextHint;
    bool checkingHint;
    void Probe(Target t,long now)
    {
        var d=guide.Data;
        if(!d.Hints || d.Hint!="" || checkingHint || now<nextHint || !engine.IsCompletedSuccessfully || engine.Result==null ||
            Coach.Norm(d.Zone)!=Coach.Norm(d.Current.Zone))return;
        nextHint=now+6000;
        int rev=d.Revision;
        checkingHint=true;
        _=Task.Run(()=>{
            try{
                if(!worker.Wait(0))return;
                try{
                    if(!Capture.Current(t))return;
                    int w=Math.Min(t.Width/3,t.Height*9/20),h=t.Height/2;
                    using var bmp=new System.Drawing.Bitmap(w,h,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                    using(var g=System.Drawing.Graphics.FromImage(bmp))
                        g.CopyFromScreen(t.Left+t.Width-w,t.Top+t.Height/5,0,0,bmp.Size);
                    if(!Capture.Current(t))return;
                    var mem=bmp.LockBits(new(0,0,w,h),System.Drawing.Imaging.ImageLockMode.ReadOnly,bmp.PixelFormat);
                    byte[] raw=new byte[w*h*4],grey=new byte[w*h];
                    try{Marshal.Copy(mem.Scan0,raw,0,raw.Length);}finally{bmp.UnlockBits(mem);}
                    for(int i=0;i<grey.Length;i++)grey[i]=raw[4*i+1]>128&&raw[4*i+2]>130?(byte)0:(byte)255;
                    Array.Clear(raw);
                    var lines=engine.Result.Read(grey,w,h).Where(x=>x.Confidence>=66).Select(x=>x.Text).ToArray();
                    Array.Clear(grey);
                    Dispatch(()=>{if(rev==d.Revision && Capture.Current(t))d.Observe(lines);});
                }finally{worker.Release();}
            }catch(Exception){/* Optional hints never block gameplay or F9. */}
            finally{Dispatch(()=>checkingHint=false);}
        });
    }
    void HideHud()
    {
        hudKey="";done.Want(0);undo.Want(0);bar.ClearFrame();coachLayer.ClearFrame();
    }
    void TickGuide(Target? active,long now)
    {
        act.Want(active.HasValue?0x74:0);
        if(act.Failed&&!actWarned){actWarned=true;Tip("F5 in use","Open F3 > Campaign > List instead.",true);}
        if(active is not Target t){if(hudKey!="")HideHud();collapse=now+10000;return;}
        var d=guide.Data;
        if(gameWindow!=t.Window){gameWindow=t.Window;ResetReader();collapse=now+10000;}
        if(d.Enabled&&!reading&&now>=nextRead){nextRead=now+1000;Poll(t);}
        var state=pinState!=""?pinState:clearKey.Failed?"F11 busy":pinKey.Failed?"F10 busy":scanStatus!=""?scanStatus:pinCount!=""?pinCount:pending!=null?"Scanning":quick.Phase switch{UpdatePhase.Checking=>"Checking",UpdatePhase.Downloading=>"Updating",UpdatePhase.Ready=>"Update ready",UpdatePhase.Failed=>"Check failed",_=>d.SaveError?"Save failed":act.Failed?"F5 busy":done.Failed?"F4 busy":scan.Failed?"Scan busy":d.Enabled&&d.Log!="Connected"?"Check log":"Running"};
        bool scanning=session.ScanActive;
        var nowUtc=DateTimeOffset.UtcNow;
        var rates=scanning?market.Snapshot.Rates:null;
        if(rates?.Expired(nowUtc)==true)rates=null;
        bool cached=rates?.Cached(nowUtc)==true;
        bool small=!scanning && d.Bar==1 && now>=collapse && state=="Running";
        bool bottom=d.Enabled&&!d.Paused&&!shown&&!settingsTarget.HasValue&&(d.Zone!=""||d.P.Cursor!=0||d.P.Manual);
        if(bottom && pinTask==null)Probe(t,now);
        // Only take the key from the game while the guide is on screen.
        d.Expire(now);done.Want(bottom?0x73:0);undo.Want(bottom&&d.Ticked>=0?0x71:0);
        string key=$"{t} {small} {bottom} {d.Revision} {state} {pinCount} {session.Key} {d.Bar} {renderer.Mode} {scanning} {rates} {cached}";
        if(key==hudKey)return;
        hudKey=key;
        float k=Math.Clamp(Math.Min(t.Width/1920f,t.Height/1080f),.67f,2.6f)*new[]{.87f,1f,1.13f}[d.Size];
        void PaintStrip(LayerWindow w,bool top,bool show){
            if(!show){w.ClearFrame();return;}
            using var bmp=renderer.Strip(top?Math.Min(t.Width/586f,Math.Max(.85f,k)):k,
                d,top,state,session.KeyName,small,scanning,rates,cached);
            int y=top?t.Top:t.Top+t.Height-(int)(t.Height*.022)-bmp.Height;
            w.Paint(new(t.Window,t.Left+(t.Width-bmp.Width)/2,y,bmp.Width,bmp.Height),Frames.Copy(bmp));
        }
        PaintStrip(bar,true,d.Bar!=2);
        PaintStrip(coachLayer,false,bottom);
    }
}
