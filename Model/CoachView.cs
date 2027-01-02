using System.Text.RegularExpressions;
using SkiaSharp;
namespace ExileAssist;

public sealed class GuideView(Coach data)
{
    public Coach Data=data;
    public ExchangeRates? Rates;
    public readonly AppSettings App=new();
    public int Tab,Act,Page;
    public bool Bonuses,MissingOnly;
    public int Detail=-1;
    public string Path="";
    public Objective[] List()=>Bonuses?Coach.Rewards(Act).Where(o=>!MissingOnly||!Data.P.Done.Contains(o.Id)).ToArray():Data.Route().Where(o=>o.Act==Act).ToArray();
    public void Follow()
    {
        Detail=-1;Act=Data.Current.Act;Bonuses=false;Page=Math.Max(0,Array.IndexOf(List(),Data.Current)/6);
    }
    public int Hit(float x,float y)
    {
        if(Renderer.Controls[6].Has(x,y))return 6;
        if(Tab==4){
            if(Bonuses&&Detail>=0){
                if(y>=371&&y<=407&&x>=22&&x<518)return x<240?86:87;
                return -1;
            }
            if(y>=58 && y<102 && x>=22 && x<358)return 50+(int)(x-22)/56;
            if(y>=58 && y<102 && x>=362 && x<518)return 56;
            if(Bonuses&&y>=103&&y<128&&x>=382&&x<518)return 85;
            if(Bonuses&&y>=372&&y<406&&x>=22&&x<518)return x<132?80:x>=408?84:82;
            if(y>=128 && y<368 && x>=22 && x<518)return (x<69?60:70)+(int)(y-128)/40;
            if(y>=372 && y<406 && x>=22 && x<518)return 80+(int)(x-22)/100;
            return -1;
        }
        if(y>=58 && y<100 && x>=22 && x<518)return 20+(int)((x-22)*5/496);
        if(Tab<2)return y>=100||y<55?Renderer.MenuHit(x,y,Tab==1):-1;
        if(Renderer.Controls[7].Has(x,y))return 7;
        if(Tab==5)return App.Hit(x,y);
        if(x>=22&&x<518&&y>=110&&y<330){
            int i=(int)(y-110)/44;
            if(Tab==2 && i==1)return x>=412?39:31;
            if(Tab==2 && i==2 && x>=205)return 90+(int)(x-205)/105;
            if(Tab==3 && i<=2 && x>=205)return 93+i*3+(int)(x-205)/105;
            return (Tab==2?30:40)+i;
        }
        return -1;
    }
    public void Click(int id)
    {
        var d=Data;
        switch(id){
            case >=20 and <=24:App.Reset();Tab=id==24?5:id-20;break;
            case >=90 and <=92:d.Mode=id-90;d.Adjust();break;
            case >=93 and <=95:d.Size=id-93;break;
            case >=96 and <=98:d.Opacity=id-96;break;
            case >=99 and <=101:d.Bar=id-99;break;
            case 30:d.Enabled=!d.Enabled;break;
            case 32:d.Mode=(d.Mode+1)%3;d.Adjust();break;
            case 34:d.Hints=!d.Hints;d.Hint="";break;
            case 39:Follow();Tab=4;break;
            case 40:d.Size=(d.Size+1)%3;break;
            case 41:d.Opacity=(d.Opacity+1)%3;break;
            case 42:d.Bar=(d.Bar+1)%3;break;
            case 43:d.Enabled=!d.Enabled;break;
            case 44:d.Size=d.Opacity=1;d.Bar=0;break;
            case >=50 and <=55:Act=id-49;Page=0;break;
            case 56:Bonuses=!Bonuses;MissingOnly=false;Page=0;Detail=-1;break;
            case 85:MissingOnly=!MissingOnly;Page=0;break;
            case 86:Detail=-1;break;
            case 87:if(Detail>=0){d.Toggle(Detail);Detail=-1;}break;
            case >=60 and <=75:
                int i=Page*6+id%10;
                if(i<List().Length){int key=List()[i].Id;if(id<70)d.Toggle(key);else if(Bonuses)Detail=key;else{d.Jump(key);Follow();}}
                break;
            case 80:Page=Math.Max(0,Page-1);break;
            case 81:d.Move(-1);Follow();break;
            case 82:Follow();break;
            case 83:d.Move(1);Follow();break;
            case 84:Page=Math.Min(Math.Max(0,(List().Length-1)/6),Page+1);break;
        }
        d.Revision++;
    }
}
public sealed partial class Renderer
{
    const string Gold="#F1CB85",White="#F4F3EE",Muted="#ADB9C2",Mint="#70E4BB",Dark="#101417";
    static SKBitmap Surface(float k,int w,int h)=>new((int)Math.Round(w*k),(int)Math.Round(h*k),SKColorType.Bgra8888,SKAlphaType.Premul);
    void RatePair(SKCanvas c,int x,string from,string to,decimal? rate)
    {
        string left="1 "+from,right=Book.Amount(rate)+" "+to;
        using var font=new SKFont(bold,13);
        float leftWidth=font.MeasureText(left),rightWidth=Math.Min(108,font.MeasureText(right));
        float start=x-(leftWidth+rightWidth+76)/2;
        Sprite(c,from.ToLowerInvariant(),null,new(start,37,20,20));
        Text(c,left,start+26,47,13,Ink(from.ToLowerInvariant()));
        Text(c,"=",start+38+leftWidth,47,13,Muted,SKTextAlign.Center,false);
        Text(c,right,start+50+leftWidth,47,13,Ink(to.ToLowerInvariant()),limit:108);
        Sprite(c,to.ToLowerInvariant(),null,new(start+56+leftWidth+rightWidth,37,20,20));
    }
    public SKBitmap Notice(float k,string title,string detail)
    {
        const int w=586,h=66;
        var image=Surface(k,w,h);
        using var c=new SKCanvas(image);c.Clear(SKColors.Transparent);c.Scale(k);
        Box(c,new(0,0,w,h),7,"#F9090D11",Gold,1.5f);
        Text(c,title,w/2f,22,16,Gold,SKTextAlign.Center,limit:w-32);
        Text(c,detail,w/2f,46,13.5f,White,SKTextAlign.Center,false,w-32);
        return image;
    }
    public const int BarWidth=522;
    public SKBitmap Strip(float k,Coach d,bool top,string status,string key,bool compact=false,
        bool scanning=false,ExchangeRates? rates=null,bool cached=false)
    {
        compact&=!scanning;
        if(!top)return Step(k,d);
        int w=compact?106:BarWidth,h=scanning?64:32;
        var image=Surface(k,w,h);
        using var c=new SKCanvas(image);c.Clear(SKColors.Transparent);c.Scale(k);
        string bg=new[]{"#950A0E11","#D3090D11","#F9090D11"}[d.Opacity];
        Box(c,new(0,-7,w,h+7),7,bg,"#30FFFFFF");
        Dot(c,12,15.5f,3,status=="Running"||status.EndsWith(" pin")||status.EndsWith(" pins")?Mint:Gold);
        Text(c,status,22,15.5f,12,White,strong:false,limit:78);
        if(!compact){
            Box(c,new(101,8,1,15),0,"#30FFFFFF");
            void Shortcut(int x,int width,string hotkey,string label,bool active=false){
                if(active){
                    Box(c,new(x,0,width,31),0,"#1768FFCA");
                    Box(c,new(x,29,width,2),0,Mint);
                }
                int offset=hotkey.Length==3?31:24;
                Text(c,hotkey,x+8,15.5f,12,active?Mint:Gold);
                Text(c,label,x+8+offset,15.5f,12,active?Mint:White,strong:false,limit:width-offset-9);
            }
            Shortcut(105,63,"F4","Done");
            Shortcut(168,60,"F5","Acts");
            // Story keys on the left, general keys on the right.
            Box(c,new(237,8,1,15),0,"#30FFFFFF");
            Shortcut(248,66,"F8","Menu");
            Shortcut(314,64,key,"Scan",scanning);
            Shortcut(378,62,"F10","Pin");
            Shortcut(440,80,"F11","Unpin");
        }
        if(scanning){
            Box(c,new(7,31,w-14,1),0,"#26FFFFFF");
            if(rates==null || (rates.DivineChaos==null && rates.ChaosExalted==null))
                Text(c,"Rates unavailable   ·   F8  →  App  →  Refresh prices",261,47,12,Muted,SKTextAlign.Center);
            else{
                RatePair(c,126,"Divine","Chaos",rates.DivineChaos);
                RatePair(c,369,"Chaos","Exalted",rates.ChaosExalted);
                Box(c,new(251,40,1,14),0,"#38FFFFFF");
                if(cached)Text(c,"Cached",516,47,10,Gold,SKTextAlign.Right,limit:36);
            }
        }
        c.Flush();return image;
    }
    float Wide(string text,float size,bool strong,float limit)
    {
        return Math.Min(limit,Parts(text).Sum(p=>Part(p,size,strong)));
    }
    // An area to go to always looks the same: an orange door, as on the game's map, and its name in orange.
    const string Door="#FF9D5C";
    static readonly Regex Names=new("(?<=[Gg]o to (?:the )?)(?:town|"+string.Join('|',Coach.All.Select(o=>o.Zone).Append("Ziggurat Refuge").Distinct().SelectMany(z=>new[]{z,z.StartsWith("The ")?z[4..]:z})
        .Distinct().OrderByDescending(z=>z.Length).Select(Regex.Escape))+")(?![a-z])");
    static readonly Regex Onward=new("^ → ("+string.Join('|',Coach.All.Select(o=>o.Zone).Distinct().SelectMany(z=>new[]{z,z.StartsWith("The ")?z[4..]:z}).Distinct().OrderByDescending(z=>z.Length).Select(Regex.Escape))+")(?![a-z])");
    public static List<(string Text,bool Area)> Parts(string text)
    {
        List<(string,bool)> parts=[];text=MacKeys.Local(text);int last=0;
        foreach(Match m in Names.Matches(text)){
            if(m.Index<last)continue;
            if(m.Index>last)parts.Add((text[last..m.Index],false));
            parts.Add((m.Value,true));last=m.Index+m.Length;
            // The area inside or behind it, such as Fallen Estates → Den of Pleasure.
            while(Onward.Match(text[last..]) is {Success:true} next){parts.Add((" → ",false));parts.Add((next.Groups[1].Value,true));last+=next.Length;}
        }
        if(last<text.Length)parts.Add((text[last..],false));
        return parts;
    }
    float Part((string Text,bool Area) p,float size,bool strong)
    {
        using var font=new SKFont(strong || p.Area?bold:regular,size){Edging=SKFontEdging.Antialias,Subpixel=true};
        return font.MeasureText(p.Text)+(p.Area?size*.58f+5:0);
    }
    void Line(SKCanvas c,string text,float x,float y,float size,string color,bool strong,float limit)
    {
        float width=Wide(text,size,strong,99999);if(width>limit)size*=limit/width;
        foreach(var p in Parts(text)){
            float w=Part(p,size,strong);
            if(!p.Area)Text(c,p.Text,x,y,size,color,strong:strong);
            else{
                float h=size*.82f,d=size*.58f,top=y-h/2;
                using var paint=new SKPaint{Color=C(Door),IsAntialias=true};using var door=new SKPath();
                door.MoveTo(x,top+h);door.LineTo(x,top+d/2);door.ArcTo(new SKRect(x,top,x+d,top+d),180,180,false);door.LineTo(x+d,top+h);door.Close();
                c.DrawPath(door,paint);Text(c,p.Text,x+d+5,y,size,Door);
            }
            x+=w;
        }
    }
    public float Length(string text,float size,bool strong)=>Wide(text,size,strong,9999);
    // Everything to do in this area in order, then where to go. The log does not show kills or items, so nothing here waits for a key.
    SKBitmap Step(float k,Coach d)
    {
        const int left=68,edge=15,most=492;
        var o=d.Current;bool travel=d.Away;
        List<(string Label,string Text,string Bonus,string Color)> rows=[];
        void Add(string label,string text,string bonus="",string color=Muted)=>rows.Add((label,text,bonus,color));
        string act="ACT "+o.Act;
        if(d.Errands() is {} errands){
            for(int i=0;i<errands.Count;i++)Add(i==0?act:i==1?"NEXT":"THEN",errands[i].Text,errands[i].Bonus);
        }else if(travel){
            string how=d.Road(o);
            Add(act,d.Go(o),d.Reward(o));
            if(how!="")Add("HOW",char.ToUpperInvariant(how[0])+how[1..]);
            Add("NEXT",o.Lines[0]);
        }else{
            bool done=d.P.Done.Contains(o.Id);
            int first=d.FirstLine(o);string label="NEXT";
            // After a line that sends the player away, the way back has to be said.
            string Now(string text)=>rows.Any(r=>Parts(r.Text).Any(p=>p.Area))?text:d.Here(text);
            void Step(Objective x,int from){for(int i=from;i<x.Lines.Length;i++){Add(label,Now(x.Lines[i]),i==x.RewardLine?d.Gain(x):"");label="THEN";}}
            if(d.Forgot() is {} forgot){Add("MISSED","Go to "+d.Near(forgot),d.Reward(forgot));label="THEN";}
            if(d.First is {} side){string door=d.Leave(side);int at=door.IndexOf(": ");Add(act,at<0?door:door[..at],d.Reward(side));if(at>0)Add("HOW",char.ToUpperInvariant(door[at+2])+door[(at+3)..]);act="NEXT";label="THEN";}
            Add(act,done && d.Route().All(x=>d.P.Done.Contains(x.Id))?"Route complete   ·   F5 to review":d.Here(o.Lines[first])+(d.First!=null && d.Beyond is {} story?" → go to "+story.Zone:""),first>=o.RewardLine?d.Gain(o):"");
            if(d.Hint!="")Add("CHECK",d.Hint,"",Gold);
            Step(o,first+1);
            foreach(var next in d.Shown().Skip(1))Step(next,0);
            if(d.First==null && d.Ahead() is {} area && d.Leaving(rows.Count)){
                string exit=d.Fin?"Go to Ngakanu: Shark Fin to Kaimana":d.Leave(area),reward=d.Fin?Coach.All.First(x=>x.Zone=="Whakapanu Island").Bonus:d.Reward(area);
                Add(d.Behind(area)?"MISSED":label,exit,Wide(exit,13,false,999)+edge+Wide(reward,13,true,190)<=most?reward:"");
            }
        }
        // Long rewards keep a readable size. The text beside them gets what is left.
        float Room(string reward)=>reward==""?486:most-edge-Wide(reward,13,true,190);
        float Row(int i)=>Wide(rows[i].Text,i==0?15:13,i==0,Room(rows[i].Bonus))+(rows[i].Bonus==""?0:edge+Wide(rows[i].Bonus,13,true,190));
        int w=(int)Math.Ceiling(left+Enumerable.Range(0,rows.Count).Max(Row))+edge,h=rows.Count==1?32:11+22*rows.Count;
        var image=Surface(k,w,h);
        using var c=new SKCanvas(image);c.Clear(SKColors.Transparent);c.Scale(k);
        Box(c,new(0,0,w,h),7,new[]{"#950A0E11","#D3090D11","#F9090D11"}[d.Opacity],"#B59C8055");
        for(int i=0;i<rows.Count;i++){
            var (name,text,bonus,color)=rows[i];int y=i==0?16:18+22*i;
            Text(c,name,15,y,i==0 && name!="MISSED"?13:11,i==0 || name=="MISSED" || name.StartsWith("ACT")?Gold:color);
            Line(c,text,left,y,i==0?15:13,i==0?White:color,i==0,Room(bonus));
            Text(c,bonus,w-edge,y,13,Mint,SKTextAlign.Right,limit:190);
        }
        c.Flush();return image;
    }
    public SKBitmap Panel(float k,GuideView v,string league,string key,UpdateView u,int hover)
    {
        Diagnostics=v.Tab==1;var d=v.Data;
        var im=Menu(k,league,key,u,hover,v.Rates);using var c=new SKCanvas(im);c.Scale(k);
        void Button(float x,float y,float w,string s,bool active,int id){
            Box(c,new(x,y,w,32),5,active?"#303126":hover==id?"#26343B":"#1B2329",active?Gold:"#35434B");
            Text(c,s,x+w/2,y+16,12,active?Gold:White,SKTextAlign.Center,limit:w-12);
        }
        if(v.Tab==4){
            Box(c,new(6,6,478,51),0,Dark);
            Text(c,v.Bonuses?"Permanent Bonuses":"Campaign",22,30,v.Bonuses?18:21,White);
            Text(c,d.Profile+(d.P.Level>0?"   Lv "+d.P.Level:"")+"   /   "+Coach.Modes[d.Mode],465,31,13,Mint,SKTextAlign.Right,limit:v.Bonuses?215:291);
            Box(c,new(8,55,524,397),0,Dark);
            if(v.Bonuses && v.Detail>=0){
                var reward=Coach.All[v.Detail];bool claimed=d.P.Done.Contains(v.Detail);
                Text(c,$"ACT {reward.Act}    /    {reward.Zone}",24,96,14,Gold,limit:490);
                Text(c,reward.Bonus,24,140,21,Mint,limit:490);
                Line(c,reward.Lines[reward.RewardLine],24,182,14,White,true,492);
                int lineY=226;
                foreach(var line in reward.Details.Split('~')){
                    Text(c,line,24,lineY,13,Muted,strong:false,limit:490);lineY+=26;
                }
                Button(22,373,211,"Back to bonuses",false,86);
                Button(245,373,273,claimed?"Undo":"Mark as claimed",true,87);
                Text(c,"Passive points are ticked for you. Tick the others if you like.",270,431,12,Muted,SKTextAlign.Center,false);
                c.Flush();return im;
            }
            for(int i=1;i<=6;i++){
                int left=22+56*(i-1);
                var total=Coach.Rewards(i).Length;int missing=d.Missing(i);
                Box(c,new(left,58,52,43),5,i==v.Act?"#263C36":hover==49+i?"#26343B":"#1B2329",i==v.Act?Mint:"#35434B");
                Text(c,"Act "+i,left+26,70,12,White,SKTextAlign.Center);
                Text(c,$"{total-missing}/{total}",left+26,89,11,missing==0?Mint:Muted,SKTextAlign.Center);
            }
            Button(362,64,156,v.Bonuses?"Campaign steps":"Permanent Bonuses",true,56);
            var list=v.List();int pages=Math.Max(1,(list.Length+5)/6);v.Page=Math.Clamp(v.Page,0,pages-1);
            if(v.Bonuses){
                int missing=d.Missing(v.Act),total=Coach.Rewards(v.Act).Length;
                Text(c,$"{total-missing} ticked   ·   {missing} not ticked    /    Page {v.Page+1} of {pages}",22,115,11,d.SaveError?Gold:Muted,limit:340);
                Text(c,v.MissingOnly?"Show all":"Not ticked only",516,115,12,hover==85?White:Mint,SKTextAlign.Right);
            }else{
                Text(c,$"{list.Count(a=>d.P.Done.Contains(a.Id))}/{list.Length} steps   ·   {v.Page+1}/{pages} pages",22,115,11,Muted);
                Text(c,d.SaveError?"Save failed":d.Zone==""?d.Log:d.Zone,518,115,11,Gold,SKTextAlign.Right,limit:220);
            }
            int j=0;
            foreach(var o in list.Skip(v.Page*6).Take(6)){
                int y=128+j*40;bool now=!v.Bonuses&&d.Current==o,done=d.P.Done.Contains(o.Id);
                Box(c,new(22,y,496,39),3,now?"#26372F":hover==70+j?"#202B32":"#171D21");
                Box(c,new(35,y+10,19,19),4,done?Mint:Dark,hover==60+j?Gold:Muted);
                if(done){Box(c,new(40,y+15,9,9),2,Dark);}
                Text(c,(now?"NOW    ":"")+o.Zone,70,y+10,11,now?Mint:Gold,limit:240);
                Text(c,o.Bonus,507,y+10,11,Mint,SKTextAlign.Right,limit:189);
                Line(c,o.Lines[0],70,y+27,13,done?Muted:White,now,436);j++;
            }
            if(list.Length==0)Text(c,"All bonuses ticked for this act",270,213,14,Muted,SKTextAlign.Center);
            if(v.Bonuses){
                Button(22,373,105,"< Page",false,80);
                Button(136,373,268,"Current campaign step",false,82);
                Button(413,373,105,"Page >",false,84);
                Text(c,d.SaveError?"Save failed. Changes are in memory only.":"Square   Tick / undo       Row   Reward details       F5   Close",270,431,12,d.SaveError?Gold:Muted,SKTextAlign.Center,false);
            }else{
            int idx=0;foreach(string title in new[]{"< Page","Back","Current","Skip","Page >"}){
                Button(22+idx*100,373,96,title,idx==2,80+idx);idx++;
            }
            Text(c,"Square   Tick / undo      Row   Set current step      F5   Close",270,431,12,Muted,SKTextAlign.Center,false);
            }
        }else{
            Box(c,new(12,53,516,48),0,Dark);
            Box(c,new(22,58,496,38),9,"#080C10");
            for(int i=0;i<5;i++){
                bool selected=v.Tab==(i==4?5:i);
                if(selected||hover==20+i)Box(c,new(25+i*99,61,94,32),7,selected?"#253C38":"#20282F");
                Text(c,new[]{"Prices","Scan results","Campaign","Appearance","App"}[i],72+i*99,77,12.5f,selected?Mint:hover==20+i?White:Muted,SKTextAlign.Center);
            }
            if(v.Tab==5)AppPanel(c,v.App,league,key,hover);
            else if(v.Tab>=2){
                Box(c,new(15,103,510,239),0,Dark);
                bool guide=v.Tab==2;
                string[] titles=guide?["Campaign guide","Character","Route","Game log","Quest hints"]:["Overlay size","Background","Top bar","Campaign guide","Restore defaults"];
                string[] hints=guide?["Show the next step in game","Keep progress per character","Choose your priorities","Tracks area changes","Read quest text every 6 seconds"]:["Top bar and guide","Choose how dark it looks","Collapse after 10 seconds","Show steps during acts","Reset the overlay appearance"];
                for(int i=0;i<5;i++){
                    int y=129+i*44,id=(guide?30:40)+i;
                    if(i>0)Box(c,new(22,y-22,496,1),0,"#273036");
                    Text(c,titles[i],22,y-7,13,White);
                    Text(c,hints[i],22,y+9,11,Muted,strong:false,limit:176);
                    if((guide && i==2)||(!guide && i<=2)){
                        var labels=guide?new[]{"Speedrun","Recommended","Completionist"}:i==0?["Small","Normal","Large"]:i==1?["Light","Medium","Dark"]:new[]{"Always","Collapse","Hidden"};
                        int chosen=guide?d.Mode:i==0?d.Size:i==1?d.Opacity:d.Bar;
                        Box(c,new(205,y-15,313,30),7,"#080C10");
                        for(int n=0;n<3;n++){
                            bool active=chosen==n;
                            if(active||hover==(guide?90:93+i*3)+n)Box(c,new(207+105*n,y-13,99,26),5,active?"#29423B":"#26343B");
                            Text(c,labels[n],257+n*105,y,11.5f,active?Mint:Muted,SKTextAlign.Center,limit:93);
                        }
                    }else if(guide && i==1){
                        Text(c,d.Profile+(d.P.Level>0?"   Lv "+d.P.Level:""),205,y,12,hover==31?Mint:White,limit:127);
                        Text(c,"Change",398,y,12,hover==31?White:Mint,SKTextAlign.Right);
                        Button(412,y-16,106,"F5   Checklist",false,39);
                    }else if(guide && i==3){
                        Dot(c,212,y,3,d.Log=="Connected"?Mint:Gold);
                        Text(c,d.Log,223,y,12,d.Log=="Connected"?Mint:Gold,limit:180);
                        Button(412,y-16,106,"Choose file",false,33);
                    }else if(!guide&&i==4)Button(412,y-16,106,"Reset",false,44);
                    else{
                        bool enabled=guide&&i==4?d.Hints:d.Enabled;
                        Text(c,enabled?"On":"Off",461,y,12,hover==id?White:enabled?Mint:Muted,SKTextAlign.Right);
                        Box(c,new(474,y-10,40,20),10,enabled?Mint:"#48525C");
                        Dot(c,enabled?504:484,y,7,Dark);
                    }
                }
                string note=d.SaveError?"Could not save campaign progress":!guide?"F10 changes colour. Tap F11 on a pin to remove it. Hold F11 for 1s to clear all.":v.Path==""?d.Log=="Connected"?"Area tracking is active. Open F5 to review your progress.":"Choose Client.txt from your game’s logs folder to track areas.":v.Path.Length>70?"…"+v.Path[^69..]:v.Path;
                Text(c,note,22,335,10.5f,Muted,strong:false,limit:495);
            }
        }
        c.Flush();return im;
    }
}
