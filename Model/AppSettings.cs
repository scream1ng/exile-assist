using SkiaSharp;
namespace ExileAssist;

public enum AppPage { Main,Leagues,Help,Exit }
public sealed class AppSettings
{
    public AppPage Page;
    public string[] Choices=[];
    public int Offset;
    public string State="";
    public bool Auto,Busy,Conflict;
    public void Reset(){Page=AppPage.Main;Offset=0;}
    public int Hit(float x,float y){
        if(x<22||x>=518||y<107||y>=340)return -1;
        if(Page==AppPage.Leagues){
            if(y<141)return x>=443?117:x>=366&&Offset+5<Choices.Length?116:x>=296&&x<366&&Offset>0?115:-1;
            int i=(int)(y-141)/39;
            return i<5&&Offset+i<Choices.Length?120+i:-1;
        }
        if(Page!=AppPage.Main){
            if(y<253||y>=289)return -1;
            if(x>=280)return Page==AppPage.Exit?118:112;
            return x<266?117:-1;
        }
        int row=(int)(y-107)/46;
        return row switch {
            0=>110,
            1=>x>=400?113:x>=322?112:x>=240?111:-1,
            2=>x>=370&&!Busy?114:-1,
            3=>125,
            4=>x>=370?126:-1,
            _=>-1};
    }
    public void Navigate(int id){
        switch(id){
            case 110:Offset=0;Page=AppPage.Leagues;break;
            case 113:Page=AppPage.Help;break;
            case 115:Offset=Math.Max(0,Offset-5);break;
            case 116:if(Offset+5<Choices.Length)Offset+=5;break;
            case 117:Reset();break;
            case 126:Page=AppPage.Exit;break;
        }
    }
}
public sealed partial class Renderer
{
    void AppPanel(SKCanvas c,AppSettings s,string league,string key,int hover){
        Box(c,new(15,103,510,239),0,Dark);
        void Btn(int id,int x,int y,int width,string label,bool selected=false,bool danger=false,bool disabled=false){
            string ink=disabled?Muted:danger?"#FFAE9C":selected?Mint:White;
            Box(c,new(x,y-16,width,32),6,hover==id&&!disabled?"#33424C":danger?"#392420":selected?"#223C35":"#1B2329",danger?"#70443D":selected?"#467C6C":"#35434B");
            Text(c,label,x+width/2,y,12,ink,SKTextAlign.Center,limit:width-14);
        }
        if(s.Page==AppPage.Leagues){
            Text(c,"Choose your league",22,123,14,White);
            if(s.Offset>0)Btn(115,296,123,62,"Prev");
            if(s.Offset+5<s.Choices.Length)Btn(116,366,123,65,"Next");
            Btn(117,443,123,75,"Back");
            for(int i=0;i<5&&i+s.Offset<s.Choices.Length;i++){
                string name=s.Choices[s.Offset+i];
                Btn(120+i,22,160+39*i,496,name,name==league);
            }
            return;
        }
        if(s.Page!=AppPage.Main){
            bool exit=s.Page==AppPage.Exit;
            Text(c,exit?"Exit Exile Assist?":"Is F9 already in use?",270,150,19,White,SKTextAlign.Center);
            Text(c,exit?"Your game will stay open. Closing the overlay clears all pins.":"Exiled Exchange 2 can run /exit when you press F9.",270,191,13,Muted,SKTextAlign.Center,false);
            Text(c,exit?"Run ExileAssist-F9.exe to start the overlay again.":"Rebind that shortcut in the other app or switch this scanner to F7.",270,215,13,Muted,SKTextAlign.Center,false);
            Btn(117,22,271,244,exit?"Cancel":"Back");
            Btn(exit?118:112,280,271,238,exit?"Exit Exile Assist":"Use F7",!exit,exit);
            return;
        }
        string[] names=["League","Scan key","poe.ninja prices","Automatic updates","Exit Exile Assist"];
        string[] notes=["Match your character’s league",s.Conflict?key+" is busy. Try the other key.":"Choose a shortcut for price checks",s.State,"Check for new releases every 6 hours","Close the overlay and keep playing"];
        for(int i=0;i<5;i++){
            int y=130+46*i;
            if(i>0)Box(c,new(22,y-23,496,1),0,"#273036");
            Text(c,names[i],22,y-8,13,White);
            Text(c,notes[i],22,y+9,11.5f,i==1&&s.Conflict?Gold:Muted,strong:false,limit:i<2?210:338);
        }
        Btn(110,240,130,278,league+"    ›");
        Btn(111,240,176,74,"F9",key=="F9");
        Btn(112,322,176,70,"F7",key=="F7");
        Btn(113,400,176,118,"F9 conflicts");
        Btn(114,370,222,148,s.Busy?"Refreshing…":"Refresh prices",disabled:s.Busy);
        Text(c,s.Auto?"On":"Off",461,268,12,hover==125?White:s.Auto?Mint:Muted,SKTextAlign.Right);
        Box(c,new(474,258,40,20),10,s.Auto?Mint:"#48525C");
        Dot(c,s.Auto?504:484,268,7,Dark);
        Btn(126,370,314,148,"Exit…",danger:true);
    }
}
