using SkiaSharp;
namespace ExileAssist;
public enum UpdatePhase {Idle,Checking,Current,Downloading,Ready,Failed}
public sealed record UpdateView(string Running,UpdatePhase Phase,string Detail="",string Previous="")
{
    public static bool CanRestart(bool visible,bool pending,bool trayOpen)=>!visible && !pending && !trayOpen;
    public bool Busy=>Phase is UpdatePhase.Checking or UpdatePhase.Downloading;
    public string Status=>Phase switch{
        UpdatePhase.Checking=>"Checking for updates…",
        UpdatePhase.Current=>"Up to date",
        UpdatePhase.Downloading=>"Downloading v"+Detail,
        UpdatePhase.Ready=>"v"+Detail+" ready to install",
        UpdatePhase.Failed=>"Update check failed",
        _=>"Automatic checks off"};
    public string Note=>Phase switch{
        UpdatePhase.Ready=>"Restarting automatically…",
        UpdatePhase.Current=>"Checked at "+Detail,
        UpdatePhase.Failed=>"Check connection and folder",
        UpdatePhase.Downloading=>"Keep Exile Assist open",
        UpdatePhase.Checking=>"GitHub Releases",
        _=>"Manual checks available"};
    public string Button=>Phase switch{
        UpdatePhase.Ready=>"Restart now",
        UpdatePhase.Failed=>"Try again",
        UpdatePhase.Checking=>"Checking…",
        UpdatePhase.Downloading=>"Downloading…",
        _=>"Check for updates"};
}
public enum CurrencyMode {Exalted,Chaos,Divine,Auto}
public sealed partial class Renderer
{
    public void Cycle()=>Mode=(CurrencyMode)(((int)Mode+1)%4);
    public const int MenuWidth=540,MenuHeight=460;
    public bool Diagnostics;
    public static readonly Area[] Controls=[
        new(149,108,118,36),new(276,108,118,36),new(403,108,115,36),
        new(22,108,118,36),new(220,262,145,32),new(373,262,145,32),
        new(486,12,38,38),new(348,357,170,38),
        new(22,66,134,34),new(166,66,162,34),
        new(220,218,164,34),new(393,218,36,34),new(482,218,36,34),
        new(220,303,298,32)];
    public static readonly Area[] Profiles=[new(220,122,94,38),new(322,122,94,38),new(424,122,94,38)];
    public static int MenuHit(float x,float y,bool diagnostics=false)
    {
        int id=Array.FindIndex(Controls,b=>b.Has(x,y));
        if(!diagnostics || id is >=6 and <=9)return id;
        int profile=Array.FindIndex(Profiles,b=>b.Has(x,y));
        return profile<0?-1:14+profile;
    }
    public void Choose(int id,bool fast=false)
    {
        switch(id){
            case >=0 and <=3: Mode=(CurrencyMode)id;break;
            case 4: case 5: StackTotals=id==4;break;
            case 8: case 9: Diagnostics=id==9;break;
            case 10: Minimum=(Minimum+1)%4;break;
            case 11: case 12:
                if(Minimum!=0)Multiple=Math.Clamp(Multiple+(id==11?-1:1)*(fast?10:1),1,999);
                break;
            case 13: Highlight=!Highlight;break;
            case >=14 and <=16: Calibration=(Contrast)(id-14);break;
        }
    }
    public SKBitmap Menu(float scale,string league,string scanKey,UpdateView update,int hover=-1,ExchangeRates? rates=null)
    {
        var bmp=new SKBitmap((int)Math.Round(MenuWidth*scale),(int)Math.Round(MenuHeight*scale),SKColorType.Bgra8888,SKAlphaType.Premul);
        using var c=new SKCanvas(bmp);c.Clear(C("#101417"));c.Scale(scale);
        const string white="#F4F1E9",gold="#EDC988",dim="#A8B3BC",mint="#77E4BC";
        Box(c,new(0,0,540,460),6,"#101417","#8D7753",1.5f);
        Text(c,"Exile Assist",22,31,21,white);
        Text(c,"v"+update.Running,157,32,12,gold,limit:97);
        Text(c,league,470,32,12,dim,SKTextAlign.Right,false,210);
        Text(c,"×",505,30,23,hover==6?white:dim,SKTextAlign.Center,false);
        void Button(int id,string label,bool on=false,string? sprite=null){
            var b=id>=14?Profiles[id-14]:Controls[id];
            string ink=sprite!=null?Ink(sprite):on?mint:dim;
            Box(c,b,6,on?"#223C35":hover==id?"#2B343B":"#191F24",on?"#467C6C":hover==id?dim:"#364048");
            if(sprite!=null)Sprite(c,sprite,null,new(b.X+12,b.MidY-12,24,24));
            Text(c,label,b.X+(b.W+(sprite==null?0:25))/2,b.MidY,13,ink,SKTextAlign.Center,true,b.W-14);
        }
        for(int i=8;i<=9;i++){
            var b=Controls[i];bool chosen=Diagnostics==(i==9);
            Text(c,i==8?"Pricing":"Recognition",b.X+b.W/2,b.MidY-3,14,chosen?gold:hover==i?white:dim,SKTextAlign.Center);
            if(chosen)Box(c,new(b.X,97,b.W,3),1,gold);
        }
        foreach(int y in new[]{100,344,410})Box(c,new(22,y,496,1),0,"#364048");
        if(!Diagnostics){
            for(int i=0;i<4;i++){
                string name=((CurrencyMode)i).ToString();
                Button(i,name,i==(int)Mode,i==3?null:name.ToLowerInvariant());
            }
            Box(c,new(22,151,496,57),6,"#141D22","#293640");
            void Rate(int x,string from,string to,decimal? rate){
                Text(c,"1 "+from,x,191,13,Ink(from.ToLowerInvariant()));
                Text(c,"=",x+67,191,13,dim);
                Text(c,Book.Amount(rate)+" "+to,x+85,191,13,Ink(to.ToLowerInvariant()),limit:136);
            }
            Text(c,"poe.ninja   /   Exchange rates",34,166,11,dim);
            var now=DateTimeOffset.UtcNow;
            if(rates?.Expired(now)==true)rates=null;
            bool stale=rates?.Cached(now)==true;
            string stamp=rates==null?"Unavailable   ·   Refresh in App":
                (stale?"Cached   ·   ":"Checked ")+rates.Checked.ToLocalTime().ToString("dd MMM HH:mm");
            Text(c,stamp,506,166,11,stale?gold:dim,SKTextAlign.Right,false,234);
            Rate(34,"Divine","Chaos",rates?.DivineChaos);
            Box(c,new(266,181,1,18),0,"#39454D");
            Rate(284,"Chaos","Exalted",rates?.ChaosExalted);
            Text(c,"Minimum stack value",22,227,14,white);
            Text(c,Minimum==0?"Click Show all to set a filter":"Shift + click for steps of 10",22,244,11,dim,strong:false);
            Button(10,Minimum==0?"Show all":((CurrencyMode)(Minimum-1))+"   ›",Minimum!=0);
            Button(11,"−");Button(12,"+");
            Text(c,Minimum==0?"—":Multiple.ToString(),455,235,14,Minimum==0?dim:white,SKTextAlign.Center);
            Text(c,"Inventory prices",22,278,14,white);
            Button(4,"Stack total",StackTotals);Button(5,"Per item",!StackTotals);
            Text(c,"Runeshape",22,319,14,white);
            var sw=Controls[13];
            Box(c,sw,6,hover==13?"#263134":"#191F24","#364048");
            Text(c,"Highlight best reward",234,319,13,white,strong:false);
            Box(c,new(466,309,38,20),10,Highlight?mint:"#49545A");
            Dot(c,Highlight?494:476,319,7,"#101417");
        }
        else{
            Text(c,"Screen brightness",22,141,14,white);
            for(int i=0;i<3;i++)Button(14+i,((Contrast)i).ToString(),i==(int)Calibration);
            Text(c,"Choose the screen brightness, then scan again with "+scanKey+".",22,179,12,dim,strong:false);
            var s=LastScan;
            Text(c,"LAST SCAN",22,211,11,gold);
            Text(c,s.Screen,114,211,13,white);
            Text(c,$"{s.Rows} lines   ·   {s.Matched} matched   ·   {s.Retries} retries",516,211,12,dim,SKTextAlign.Right,false,250);
            for(int i=0;i<s.Details.Length;i++){
                string line=s.Details[i];
                bool missed=line.StartsWith('?');
                Text(c,line,22,237+i*21,12.5f,missed?"#F5BC75":mint,strong:false,limit:493);
            }
            if(s.Details.Length==0)Text(c,"Press "+scanKey+" in game, then F3 to review the scan.",22,255,13,dim,strong:false);
        }
        var color=update.Phase switch{UpdatePhase.Current=>mint,UpdatePhase.Failed=>"#FFA584",_=>gold};
        Dot(c,27,367,4,color);
        Text(c,update.Status,40,367,13,color,limit:195);
        if(update.Previous.Length>0)Text(c,"from v"+update.Previous,331,367,11,dim,SKTextAlign.Right,false,87);
        Text(c,update.Note,40,387,11.5f,dim,strong:false,limit:291);
        Button(7,update.Button,!update.Busy);
        int left=22;
        foreach(var shortcut in new[]{("F4","Done",65),("F5","Acts",63),("F6","Currency",90),(scanKey,"Scan",65),("F10","Pin",62),("F11","Unpin",80),("Esc","Close",70)}){
            Text(c,shortcut.Item1,left,435,11.5f,gold);
            Text(c,shortcut.Item2,left+(shortcut.Item1.Length==3?28:22),435,11.5f,dim,strong:false);
            left+=shortcut.Item3;
        }
        c.Flush();return bmp;
    }
}
