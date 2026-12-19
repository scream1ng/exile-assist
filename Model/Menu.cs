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
    public const int MenuWidth=384,MenuHeight=450;
    public static readonly Area[] Controls=[
        new(20,107,110,88),new(137,107,110,88),new(254,107,110,88),
        new(20,203,344,42),new(20,287,172,39),new(192,287,172,39),new(328,15,40,38),new(211,351,153,39)];
    public static int MenuHit(float x,float y)=>Array.FindIndex(Controls,b=>b.Has(x,y));
    public SKBitmap Menu(float scale,string league,string scanKey,UpdateView update,int hover=-1)
    {
        var bmp=new SKBitmap((int)Math.Round(MenuWidth*scale),(int)Math.Round(MenuHeight*scale),SKColorType.Bgra8888,SKAlphaType.Premul);
        using var c=new SKCanvas(bmp);c.Clear(C("#101316"));c.Scale(scale);
        const string white="#F5EFE2",gold="#DFBD83",dim="#ACB1B6";
        Box(c,new(0,0,384,MenuHeight),3,"#101316","#927853");
        Box(c,new(1,1,382,68),2,"#1D1D1D");
        Box(c,new(1,69,382,1),0,"#514334");
        Text(c,"Exile Assist",20,25,21,white);
        Text(c,"v"+update.Running,155,25,13,gold,limit:65);
        if(update.Previous.Length>0)Text(c,"from v"+update.Previous,316,25,11,dim,SKTextAlign.Right,false,92);
        Text(c,league,21,49,12.5f,dim,strong:false,limit:300);
        Text(c,"×",348,33,24,hover==6?white:dim,SKTextAlign.Center,false);
        Text(c,"PRICE CURRENCY",21,90,11,gold);
        for(int i=0;i<3;i++)
        {
            var b=Controls[i];string name=((CurrencyMode)i).ToString(),unit=name.ToLowerInvariant(),ink=Ink(unit);
            bool on=(int)Mode==i;
            Box(c,b,6,on?Tint(unit):hover==i?"#272C31":"#191D21",on||hover==i?ink:"#35393B",on?1.65f:1);
            Sprite(c,unit,null,new(b.X+32,b.Y+8,46,46));
            Text(c,name,b.X+55,b.Y+67,14,ink,SKTextAlign.Center);
            if(on)Dot(c,b.Right-11,b.Y+11,3.4f,ink);
        }
        bool auto=Mode==CurrencyMode.Auto;
        Box(c,Controls[3],6,auto?"#2F291F":hover==3?"#272C31":"#191D21",auto?gold:"#35393B");
        Dot(c,38,224,6,auto?gold:"#5D6468");Dot(c,38,224,4,"#15181B");
        if(auto)Dot(c,38,224,2.6f,gold);
        Text(c,"Auto",53,224,14,white);
        Text(c,"Divine  ›  Chaos  ›  Exalted",349,224,12,dim,SKTextAlign.Right,false);
        Text(c,"INVENTORY",21,270,11,gold);
        Box(c,new(20,287,344,39),6,"#191D21","#35393B");
        for(int i=4;i<6;i++){
            var b=Controls[i];bool on=StackTotals==(i==4);
            if(on||hover==i)Box(c,b,6,on?"#392F21":"#272C31",on?"#A18A64":"#44494D");
            Text(c,i==4?"Stack total":"Per item",b.X+86,b.MidY,13,on?gold:dim,SKTextAlign.Center);
        }
        Box(c,new(20,342,344,1),0,"#34393E");
        string accent=update.Phase switch{
            UpdatePhase.Current=>"#72DFC0",UpdatePhase.Failed=>"#FFA584",
            UpdatePhase.Ready=>gold,_=>dim};
        Dot(c,26,362,3.5f,accent);
        Text(c,update.Status,38,362,13,accent,limit:164);
        Text(c,update.Note,21,381,11.5f,dim,strong:false,limit:182);
        var button=Controls[7];
        bool active=hover==7&&!update.Busy;
        Box(c,button,6,update.Busy?"#191D21":active?"#463822":"#30291E",update.Busy?"#35393B":active?"#FFE0A4":"#876C43");
        Text(c,update.Button,button.X+button.W/2,button.MidY,12.5f,update.Busy?dim:gold,SKTextAlign.Center,true,137);
        Box(c,new(20,403,344,1),0,"#34393E");
        Text(c,scanKey+"   Price check",21,426,12,white,strong:false);
        Text(c,"F6   Currency     F8   Menu     Esc   Close",363,426,11,dim,SKTextAlign.Right,false);
        c.Flush();return bmp;
    }
}
