using ExileAssist;

// Follows App/Campaign.cs: the top bar, the step guide and the game log.
internal static partial class Program
{
    static string CampaignFile=>Path.Combine(folder,"campaign-080.json");
    static LogReader reader=new();
    static bool reading,checkingHint;
    static long nextRead,nextHint,collapse;
    static string hudKey="";
    static nint gameWindow;

    static string Locate(string? game)
    {
        string steam=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library/Application Support/Steam/steamapps/common/Path of Exile 2");
        foreach(string? root in new[]{game,steam}){
            if(root==null)continue;
            string log=Path.Combine(root,"Cache","Logs","Client.txt");
            if(File.Exists(log))return log;
        }
        return "";
    }
    static void Poll()
    {
        reading=true;
        var d=guide.Data;var src=reader;string path=d.ManualPath!=""?d.ManualPath:guide.Path,name=d.Profile;
        if(path=="")path=Locate(Native.GameFolder());
        _=Task.Run(()=>{
            try{
                var batch=src.Tail(path,name);
                Dispatch(()=>{
                    if(reader!=src||!d.Enabled)return;
                    int rev=d.Revision;
                    bool refresh=d.Log!=batch.Status||guide.Path!=path;
                    guide.Path=path;d.Log=batch.Status;
                    if(batch.Candidate!="")d.Candidate=batch.Candidate;
                    if(batch.Level>0 && d.P.Level!=batch.Level){d.P.Level=batch.Level;d.Revision++;}
                    foreach(string zone in batch.Claims??[])d.Claim(zone==""?d.Zone:zone);
                    if(batch.Zone!=null){
                        string old=d.Zone;d.Enter(batch.Zone);
                        if(pinTask!=null && old!="" && old!=d.Zone)ClearPin();
                    }
                    if(d.Revision!=rev){d.Save(CampaignFile);refresh=true;}
                    if(refresh)PaintMenu();
                });
            }catch(Exception){Dispatch(()=>d.Log="Log read failed");}
            finally{Dispatch(()=>reading=false);}
        });
    }
    static void ResetReader(){reader=new();guide.Path="";nextRead=0;guide.Data.Log="Waiting for log";}
    static void ConfigureGuide(int id)
    {
        var d=guide.Data;
        Dismiss();HideHud();HidePins();dialog=true;
        Volatile.Write(ref current,null); // Pause map capture too. Watch does not run while a dialog is open.
        try{
            if(id==33){
                if(Native.ChooseLog() is string file){d.ManualPath=file;ResetReader();}
            }else{
                var names=d.Saves.Keys.Append(d.Candidate).Where(n=>n!="").Distinct();
                string note=d.Candidate==""?"Guest works without a character name.":"Recent level-up (may be a party member): "+d.Candidate;
                string? name=Native.Profile(string.Join('\n',names),d.Profile,note);
                if(name=="")d.ManualPath="";
                else if(name!=null)d.Select(name);
                if(name!=null)ResetReader();
            }
            d.Save(CampaignFile);
        }finally{dialog=false;}
    }
    static void Probe(Target t,long now)
    {
        var d=guide.Data;
        if(!d.Hints||d.Hint!=""||checkingHint||now<nextHint||!engine.IsCompletedSuccessfully||engine.Result==null||
            Coach.Norm(d.Zone)!=Coach.Norm(d.Current.Zone))return;
        nextHint=now+6000;
        int rev=d.Revision;
        checkingHint=true;
        _=Task.Run(()=>{
            try{
                if(!worker.Wait(0))return;
                try{
                    var raw=new byte[t.Width*t.Height*4];
                    if(Native.Grab(t,raw)!=0||!Current(t))return;
                    int w=Math.Min(t.Width/3,t.Height*9/20),h=t.Height/2;
                    var grey=new byte[w*h];
                    for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                        int i=((y+t.Height/5)*t.Width+t.Width-w+x)*4;
                        grey[y*w+x]=raw[i+1]>128&&raw[i+2]>130?(byte)0:(byte)255;
                    }
                    Array.Clear(raw);
                    var lines=engine.Result.Read(grey,w,h).Where(x=>x.Confidence>=66).Select(x=>x.Text).ToArray();
                    Array.Clear(grey);
                    Dispatch(()=>{if(rev==d.Revision && Current(t))d.Observe(lines);});
                }finally{worker.Release();}
            }catch(Exception){/* Optional hints never block gameplay or scans. */}
            finally{Dispatch(()=>checkingHint=false);}
        });
    }
    static void HideHud(){hudKey="";done.Want(0);undo.Want(0);Native.ea_hide(Bar);Native.ea_hide(Guide);}
    static void TickGuide(Target? active,long now)
    {
        act.Want(active.HasValue?0x74:0);
        if(active is not Target t){if(hudKey!="")HideHud();collapse=now+10000;return;}
        var d=guide.Data;
        if(gameWindow!=t.Window){gameWindow=t.Window;ResetReader();collapse=now+10000;}
        if(d.Enabled&&!reading&&now>=nextRead){nextRead=now+1000;Poll();}
        var state=pinState!=""?pinState:clearKey.Failed?"F11 busy":pinKey.Failed?"F10 busy":scanStatus!=""?scanStatus:pinCount!=""?pinCount:
            pending!=null?"Scanning":d.SaveError?"Save failed":act.Failed?"F5 busy":done.Failed?"F4 busy":settings.Failed?"F3 busy":currency.Failed?"F6 busy":scan.Failed?"Scan busy":
            d.Enabled&&d.Log!="Connected"?"Check log":"Running";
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
        void PaintStrip(int layer,bool top,bool show){
            if(!show){Native.ea_hide(layer);return;}
            using var bmp=renderer.Strip(top?Math.Min(t.Width/586f,Math.Max(.85f,k)):k,d,top,state,session.KeyName,small,scanning,rates,cached);
            Layer(layer,bmp,(t.Width-bmp.Width)/2,top?0:t.Height-(int)(t.Height*.022)-bmp.Height);
        }
        PaintStrip(Bar,true,d.Bar!=2);
        PaintStrip(Guide,false,bottom);
    }
}
