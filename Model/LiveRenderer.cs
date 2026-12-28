using SkiaSharp;
namespace ExileAssist;

public sealed record Badge(Hit Hit,Area Bounds,string Label,decimal? Amount,string Age,string Unit,bool Best=false);
public sealed partial class Renderer
{
    public CurrencyMode Mode=CurrencyMode.Auto;
    public static string Ink(string unit)=>unit switch{"divine"=>"#FF9147","chaos"=>"#FFDA57","exalted"=>"#71B9FF",_=>"#BEC5CE"};
    static string Tint(string unit)=>unit switch{"divine"=>"#302015","chaos"=>"#282414","exalted"=>"#102133",_=>"#191C21"};
    public static (string unit,string label) ConvertPrice(decimal amount,Quote q,CurrencyMode mode)
    {
        if(mode==CurrencyMode.Auto)return FormatPrice(amount,q);
        decimal? rate=mode switch{CurrencyMode.Divine=>q.DivineRate,CurrencyMode.Exalted=>q.ExaltedRate,_=>1};
        if(!(rate>0))return ("unknown","—");
        return (mode.ToString().ToLowerInvariant(),FormatPrice(amount/rate.Value,q,false).label);
    }
    public bool StackTotals=true;
    public static (string unit,string label) FormatPrice(decimal amount,Quote q,bool auto=true)
    {
        string unit="chaos";
        if(auto && q.DivineRate is >1 && amount>=q.DivineRate)
        {unit="divine";amount/=q.DivineRate.Value;}
        else if(auto && amount<1 && q.ExaltedRate is >0 and <1)
        {unit="exalted";amount/=q.ExaltedRate.Value;}
        string text=amount<.01m?"<0.01":amount>=999950?(amount/1000000).ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+"m":
            amount>=999.5m?(amount/1000).ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+"k":
            amount.ToString(amount>=100?"0":amount>=10?"0.#":"0.##",System.Globalization.CultureInfo.InvariantCulture);
        return (unit,text);
    }
    public List<Badge> Arrange(Result scan,DateTimeOffset now)
    {
        List<Badge> list=[];
        float k=Recognition.Scale(scan.Width,scan.Height);
        using var font=new SKFont(bold,17*k);
        var rewards=scan.Hits.Where(h=>h.Source==SourceKind.Reward && !h.Selected).ToArray();
        var totals=rewards.Where(h=>h.Quantity>0).Select(h=>h.Value(now)).OfType<decimal>().ToArray();
        decimal? highest=Highlight && totals.Length>=2?totals.Max():null;
        float rowScale=rewards.Length==0?1:Math.Clamp(rewards.Select(h=>h.Box.H).Order().ElementAt(rewards.Length/2)/30f,.72f,2.7f);
        var names=scan.Hits.Where(x=>x.Source is SourceKind.Title or SourceKind.Row).Select(x=>x.Box).ToList();
        foreach(var hit in scan.Hits)
        {
            if(hit.Selected || hit.Source==SourceKind.Card || !Passes(hit,now))continue;
            var b=hit.Box;
            string value=hit.Display(now);
            var price=hit.Value(now);
            string unit="chaos";
            if(price.HasValue && hit.Quote is {} quote)
            {
                if(!StackTotals && hit.Source!=SourceKind.Reward)price=quote.Chaos;
                (unit,value)=ConvertPrice(price!.Value,quote,Mode);
                if(hit.Quantity==null && StackTotals && unit!="unknown")value+=" ea";
                if(hit.Source==SourceKind.Reward && hit.Quantity>1)value=hit.Quantity+"× → "+value;
            }
            string age=hit.Quote==null?"":Book.Age(hit.Quote,now);
            if(age.Length>0)value+=" "+age;
            bool uncertain=hit.Quote==null;
            Area box;
            if(hit.Source==SourceKind.GemHeader)box=b;
            else if(hit.Source==SourceKind.Reward)
            {
                float scale=rowScale;
                float height=28*scale,width=127*scale;
                float left=b.Right+5*scale;
                if(left+width>scan.Width-2)left=b.X-width-6*scale;
                box=new(left,b.MidY-height/2,width,height);
            }
            else if(hit.Source is SourceKind.Cell or SourceKind.Exchange)
            {
                bool ex=hit.Source==SourceKind.Exchange;
                float height=(ex?.35f:.302f)*b.W;
                float width=uncertain?height*1.13f:Math.Min((ex?1.12f:.98f)*b.W,.98f*height+value.Length*.43f*height+height*.4f);
                bool tier=!ex && hit.Quote?.Feed=="Currency" && (hit.Name.StartsWith("Greater ")||hit.Name.StartsWith("Perfect "));
                if(tier)
                {
                    width=Math.Min(width,b.W*.657f);
                    if(value.Contains(" ea"))height=.36f*b.H;
                }
                float x=(uncertain||tier) && !ex?b.X+1:b.X+(b.W-width)*.5f;
                box=new(x,ex?b.Bottom+.035f*b.W:b.Bottom-height-.5f,width,height);
            }
            else
            {
                float height=(hit.Source==SourceKind.Title?27:23.5f)*k;
                float width=uncertain?height:Math.Max(60*k,font.MeasureText(value)+45*k);
                float gap=hit.Source==SourceKind.Row && hit.Quote?.Feed=="Essences"?37*k:11*k;
                box=new(b.Right+gap,b.MidY-height*.5f,width,height);
                if(box.Right>=scan.Width-3 || names.Any(n=>n.Overlaps(box)))
                    box=box with {X=b.X-10*k-width};
            }
            if(box.X<0 ||box.Y<0||box.Bottom>scan.Height||box.Right>scan.Width ||names.Any(n=>n.Overlaps(box))||
                list.Any(p=>p.Bounds.Overlaps(box)))continue;
            bool best=hit.Source==SourceKind.Reward && highest.HasValue && hit.Quantity>0 && price==highest;
            list.Add(new(hit,box,value,price,age,unit,best));
        }
        return list;
    }
    // Tier of each carried rune. Violet marks the best one unless every recipe ties.
    void Carried(SKCanvas c,List<RuneRow> rows)
    {
        const string violet="#C79BFF";
        if(rows.Count==0)return;
        int best=rows.Max(Runeshapes.Rank);
        bool contest=Highlight && best>0 && rows.Any(r=>Runeshapes.Rank(r)<best);
        foreach(var row in rows)for(int i=0;i<row.Tiles.Length;i++)if(!row.Gold[i])
            Box(c,row.Tiles[i],1,"#B02B2620");
        foreach(var row in rows)for(int i=0;i<row.Tiles.Length;i++)if(row.Gold[i])
        {
            var t=row.Tiles[i];float k=t.W/46;
            var (rank,label)=Runeshapes.Tier(row.Runes[i]);
            string ink=rank switch{4=>"#FF6B61",3=>"#FF9F55",2=>"#E8C65A",1=>"#8FB4E8",_=>"#A7ADB3"};
            bool top=contest && rank==best;
            Area Grow(float m)=>new(t.X-m*k,t.Y-m*k,t.W+2*m*k,t.H+2*m*k);
            if(top)for(int g=3;g>0;g--)Box(c,Grow(3+g*1.4f),5*k,"#00000000","#40"+violet[1..],2*k);
            Box(c,Grow(2.5f),3*k,"#00000000",top?violet:ink,3*k);
            float w=(8+label.Length*9)*k,h=17*k;
            Area chip=new(t.Right+5*k-w,t.Y-7*k,w,h);
            Box(c,chip,4*k,ink,"#15110E",1.3f*k);
            Text(c,label,chip.X+w/2,chip.MidY,12.5f*k,"#15110E",SKTextAlign.Center);
        }
    }
    static void Winner(SKCanvas c,Badge badge)
    {
        const string mint="#70F5B3";
        var b=badge.Bounds;
        float k=b.H/28;
        if(badge.Hit.RewardBand is Area row && !row.Overlaps(b)){
            for(int i=3;i>0;i--){
                float margin=i*1.4f*k;
                Box(c,new(row.X-margin,row.Y-margin,row.W+2*margin,row.H+2*margin),6*k,"#00000000","#286BFFA6",2*k);
            }
            Box(c,row,5*k,"#0F4DFF97",mint,1.8f*k);
        }
        Box(c,b,5*k,"#00000000",mint,1.6f*k);
        using var path=new SKPath();
        using var paint=new SKPaint{IsAntialias=true,Color=C(mint)};
        for(int i=0;i<10;i++){
            float a=i*MathF.PI/5-MathF.PI/2,r=(i%2==0?8:3.75f)*k;
            float x=b.Right-14*k+MathF.Cos(a)*r,y=b.MidY+MathF.Sin(a)*r;
            if(i==0)path.MoveTo(x,y);else path.LineTo(x,y);
        }
        path.Close();c.DrawPath(path,paint);
    }
    void BadgePrice(SKCanvas c,Badge badge)
    {
        var b=badge.Bounds;
        bool small=badge.Hit.Source is SourceKind.Cell or SourceKind.Exchange;
        bool unknown=badge.Hit.Quote==null;

        float h=b.H;
        string unit=badge.Amount==null?"unknown":badge.Unit;
        string ink=Ink(unit);
        Box(c,b,unknown?h*.35f:h*.19f,Tint(unit),"#99"+ink[1..],Math.Max(.8f,h*.041f));
        if(badge.Best)Winner(c,badge);
        float inset=badge.Best?h*.83f:0;
        if(unit=="unknown" && !unknown){Text(c,badge.Label,b.X+(b.W-inset)/2,b.MidY,h*.56f,ink,SKTextAlign.Center,true,b.W-2-inset);return;}
        if(unknown){Text(c,"?",b.X+b.W/2,b.MidY,h*.73f,ink,SKTextAlign.Center);return;}
        bool each=badge.Label.Contains(" ea");
        string label=badge.Label.Replace(" ea","").Split(' ')[0];
        float side=h*(small?.80f:.85f);
        float x=b.X+h*.08f;
        if(small && (each || badge.Age!=""))
        {
            side=h*.57f;
            Sprite(c,badge.Unit,null,new(x,b.Y,side,side));
            Text(c,badge.Age!=""?badge.Age:"ea",x+side/2,b.Bottom-.21f*h,.41f*h,"#F1DAB3",SKTextAlign.Center);
        }
        else Sprite(c,badge.Unit,null,new(x,b.MidY-side/2,side,side));
        if(!small)label=badge.Label;
        float size=small?badge.Hit.Box.W*.201f:h*.62f;
        float room=b.Right-x-side-h*.25f-inset;
        using var font=new SKFont(bold,size);
        c.Save();c.ClipRect(R(b));c.Translate(b.Right-h*.15f-inset,b.MidY);
        c.Scale(Math.Min(1,room/Math.Max(1,font.MeasureText(label))),1);
        Text(c,label,0,0,size,ink,SKTextAlign.Right);
        c.Restore();
    }
    void Card(SKCanvas c, Hit hit,DateTimeOffset now)
    {
        var b=hit.Box;float s=b.W/233f;
        float x=b.X+b.H;
        Area body=new(x,b.Y,b.Right-x,b.H);
        var price=hit.Value(now);
        var (unit,label)=price is {} v?ConvertPrice(v,hit.Quote!,Mode):("unknown","—");
        var age=Book.Age(hit.Quote!,now);
        string col=Ink(unit);
        c.Save();c.ClipRect(R(body));
        Box(c,body,2*s,"#17191B","#474948",s);
        float split=b.Right-64*s;
        Box(c,new(split,b.Y+3*s,61*s,b.H-6*s),4*s,Tint(unit),"#65"+col[1..],s);
        if(unit!="unknown")Sprite(c,unit,null,new(split+3*s,b.MidY-10*s,20*s,20*s));
        using var numberFont=new SKFont(bold,14*s);
        c.Save();c.Translate(b.Right-7*s,b.MidY-(age!=""?5*s:0));
        c.Scale(Math.Min(1,34*s/Math.Max(1,numberFont.MeasureText(label))),1);
        Text(c,label,0,0,14*s,col,SKTextAlign.Right);c.Restore();
        if(age!="")Text(c,age,b.Right-7*s,b.MidY+10*s,10*s,"#FFD49A",SKTextAlign.Right);
        float fontSize=13.5f*s,space=split-x-11*s;
        using var font=new SKFont(regular,fontSize);
        string name=hit.Name,first=name,second="";
        if(font.MeasureText(name)>space)
        {
            float score=float.MaxValue;
            for(int i=1;i<name.Length-1;i++)if(name[i]==' ')
            {
                float cost=Math.Max(font.MeasureText(name[..i]),font.MeasureText(name[(i+1)..]));
                if(cost<score){score=cost;first=name[..i];second=name[(i+1)..];}
            }
        }
        void Draw(string line,float mid)
        {
            c.Save();c.Translate(x+6*s,mid);c.Scale(Math.Min(1,space/Math.Max(1,font.MeasureText(line))),1);
            Text(c,line,0,0,fontSize,"#F3E5C5",strong:false);c.Restore();
        }
        Draw(first,b.MidY-(second==""?0:8*s));
        if(second!="")Draw(second,b.MidY+8*s);
        c.Restore();
    }
    void ItemArt(SKCanvas c,IconIndex? icons,Hit hit,Area box)
    {
        if(icons?.Artwork(hit.Picture) is not {} data)return;
        var key="icon:"+hit.Picture;
        if(!cache.TryGetValue(key,out var image))
        {
            using var bitmap=SKBitmap.Decode(data);
            if(bitmap==null)return;
            bitmap.SetImmutable();image=SKImage.FromBitmap(bitmap);cache[key]=image;
        }
        c.DrawImage(image,R(box),Bilinear,raster);
    }
    public SKBitmap Live(Result scan,IconIndex? icons,DateTimeOffset now)
    {
        var bmp=Bitmap(scan.Width,scan.Height);
        using var c=new SKCanvas(bmp);
        c.Clear(SKColors.Transparent);
        float k=Recognition.Scale(scan.Width,scan.Height);
        var badges=Arrange(scan,now);
        foreach(var hit in scan.Hits.Where(x=>x.Source==SourceKind.Card && Passes(x,now)))Card(c,hit,now);
        foreach(var hit in scan.Hits.Where(x=>x.Selected))
            Box(c,hit.Box,k*3,"#00000000","#55E6D0",1.75f*k);
        foreach(var badge in badges)
        {
            var hit=badge.Hit;
            var b=hit.Box;
            if(hit.Source==SourceKind.Title && hit.Quote!=null)
            {
                float side=28*k;
                Area a=new(b.X-side-9*k,b.MidY-side/2,side,side);
                if(a.X>=0 && a.Y>=0 && !badges.Any(u=>u.Bounds.Overlaps(a)) && !scan.Hits.Any(u=>u.Box.Overlaps(a)))
                    ItemArt(c,icons,hit,a);
            }
            if(hit.Source==SourceKind.GemHeader){
                float scale=b.H/22;
                string name=hit.Name.Split(' ')[1];
                Box(c,b,4*scale,Tint(badge.Unit),"#65"+Ink(badge.Unit)[1..],scale);
                ItemArt(c,icons,hit,new(b.X+3*scale,b.Y+scale,20*scale,20*scale));
                Text(c,name,b.X+27*scale,b.MidY,12.5f*scale,"#F5EFDE",limit:52*scale);
                if(badge.Amount!=null)Sprite(c,badge.Unit,null,new(b.X+81*scale,b.Y+2*scale,18*scale,18*scale));
                Text(c,badge.Label,b.Right-25*scale,b.MidY,13*scale,Ink(badge.Unit),SKTextAlign.Right,true,42*scale);
                Text(c,"ea",b.Right-6*scale,b.MidY,11*scale,"#BDC5CC",SKTextAlign.Right,false);
                continue;
            }
            BadgePrice(c,badge);
        }
        Carried(c,scan.Runes);
        c.Flush();return bmp;
    }
    public string ScanStatus(Result scan,DateTimeOffset now)
    {
        if(scan.Message is string m)return m switch{
            _ when m.StartsWith("No clear")=>"No match",
            _ when m.StartsWith("OCR")=>"OCR unavailable",
            _ when m.StartsWith("Waiting")=>"Loading prices",
            _ when m.StartsWith("Tier")=>"Check tier",
            _ when m.StartsWith("Checking")=>"Scanning",
            _ when m.StartsWith("F6")=>Mode.ToString(),
            _=>"Scan failed"};
        if(Minimum>0 && scan.Hits.Any(x=>!x.Selected) && !scan.Hits.Any(x=>!x.Selected && Passes(x,now)))return "Below "+FloorLabel;
        return "";
    }
}
