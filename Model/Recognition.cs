using System.Text.RegularExpressions;
namespace ExileAssist;

public enum SourceKind { Title, Row, Cell, Exchange, Card, Reward, GemHeader }
public sealed record Hit(Area Box, SourceKind Source, string Name, Quote? Quote, int? Quantity, string? Art=null, bool Selected=false)
{
    public Area? RewardBand{get;init;}
    public string Picture=>Art??Quote?.Art??"";
    public decimal? Value(DateTimeOffset now)=>Quote is {} q && Book.Usable(q,now)?q.Chaos*(Quantity??1):null;
    public string Display(DateTimeOffset now)
    {
        if(Quote==null)return "?";
        if(Quote.At==DateTimeOffset.MinValue)return "—";
        var amount=Value(now);
        return Book.Amount(amount)+(amount!=null && Quantity==null?" ea":"");
    }
}
public sealed record Result(int Width,int Height,string League,List<Hit> Hits,string? Message=null)
{
    public string[] QuestLines{get;init;}=[];
    public List<RuneRow> Runes{get;init;}=[];
    public ScanInfo Info{get;init;}=ScanInfo.Empty;
}
public static class Recognition
{
    static readonly Regex Prefix=new(@"^(?:(\d{1,5})(?:\s*[xX×])?|[xX×]\s*(\d{1,5}))\s+",RegexOptions.Compiled);
    static readonly Regex Ratio=new(@"(?<!\d)(\d{1,5})\s*[/⁄]\s*(\d{1,5})(?!\d)",RegexOptions.Compiled);
    static readonly Regex Gem=new(@"^UNCUT (?:SKILL|SPIRIT|SUPPORT) GEM$",RegexOptions.Compiled);
    public static int? ReadRatio(string raw)
    {
        var match=Ratio.Match(raw);
        if(match.Success && int.TryParse(match.Groups[1].Value,out var n) &&
            int.TryParse(match.Groups[2].Value,out var limit) && n>0 && n<=limit)return n;
        return null;
    }
    static string Key(string raw)=>Book.Clean(raw).Replace(" ","");
    static float Center(Area a)=>a.X+a.W*.5f;
    static Area Union(Area a,Area b)
    {
        float x=Math.Min(a.X,b.X),y=Math.Min(a.Y,b.Y);
        return new(x,y,Math.Max(a.Right,b.Right)-x,Math.Max(a.Bottom,b.Bottom)-y);
    }
    sealed record Line(string Name,int? Count,Area Box,float Confidence);
    static Line? Clean(Row row,float unit)
    {
        if(row.Words.Length==0 || row.Words.Length>24)return null;
        // Ignore ornament glyphs and trailing numerical labels from an already labelled image.
        var words=row.Words.AsSpan();
        while(words.Length>0 && !words[0].Text.Any(char.IsLetterOrDigit))words=words[1..];
        while(words.Length>0 && (!words[^1].Text.Any(char.IsLetterOrDigit) ||
              Regex.IsMatch(words[^1].Text,@"^[^\w]*\d+[.,]\d+[^\w]*$")))words=words[..^1];
        if(words.Length==0)return null;
        var r=new Row(words.ToArray());
        var text=r.Text;
        var prefix=Prefix.Match(text);
        int? count=null;
        if(prefix.Success)
        {
            if(int.TryParse(prefix.Groups[1].Value+prefix.Groups[2].Value,out var n) && n>0 && words[0].Confidence>=65)count=n;
            text=text[prefix.Length..];
        }
        string title=Book.Clean(text);
        if(title.Length is <1 or >160 || r.Box.W<unit*5 || r.Box.H<unit*4)return null;
        float height=Math.Clamp(r.Words.Select(k=>k.Box.H).Order().ElementAt((r.Words.Length-1)/2),9*unit,19*unit);
        float mid=r.Words.Select(k=>k.Box.MidY).Order().ElementAt(r.Words.Length/2);
        return new(title,count,new(r.Box.X,mid-height/2,r.Box.W,height),r.Confidence);
    }
    static bool CanJoin(Area a,Area b)
    {
        float h=Math.Max(a.H,b.H),dy=b.MidY-a.MidY;
        return dy>h*.6f && dy<=h*2.35f &&
         (Math.Abs(a.X-b.X)<h*2.3f || Math.Abs(Center(a)-Center(b))<h*2.6f || Math.Abs(a.Right-b.Right)<h*1.5f);
    }
    public static List<Hit> FromRows(Book book,List<Row> rows,float unit,Func<Area,int?>? readStack=null)
    {
        var index=book.Items.GroupBy(q=>Key(q.Name)).ToDictionary(g=>g.Key,g=>g.ToArray());
        string Lookup(string raw,int? count)
        {
            string key=Key(raw);
            if(count==null || index.ContainsKey(key))return key;
            var singular=Regex.Replace(raw,@"\b(ORBS|ESSENCES|RUNES|SPLINTERS|FRAGMENTS|TABLETS|GEMS|CORES|SHARDS|OMENS)\b",m=>m.Value[..^1]);
            return Key(singular);
        }
        var lines=rows.Select(r=>Clean(r,unit)).OfType<Line>().OrderBy(l=>l.Box.MidY).ToList();
        HashSet<int> used=[];List<Hit> found=[];
        for(int i=0;i<lines.Count;i++)
        {
            if(used.Contains(i))continue;
            var line=lines[i];var box=line.Box;
            string raw=line.Name;
            string key=Lookup(raw,line.Count);
            if(line.Confidence<22)continue;
            // Test a full wrapped title before attempting either of its parts.
            for(int j=i+1;j<lines.Count && lines[j].Box.MidY-box.MidY<50*unit;j++)
            {
                var next=lines[j];
                if(used.Contains(j) || next.Count!=null || next.Confidence<20 || !CanJoin(box,next.Box))continue;
                var joined=raw+" "+next.Name;
                if(!index.ContainsKey(Lookup(joined,line.Count)) && !Gem.IsMatch(joined))continue;
                used.Add(j);raw=joined;key=Lookup(raw,line.Count);box=Union(box,next.Box);break;
            }
            bool gem=Gem.IsMatch(raw);
            if(!gem && !index.ContainsKey(key))continue;
            var below=lines.Where(l=>l.Box.MidY>box.Bottom && l.Box.MidY<box.Bottom+155*unit &&
                                    Math.Abs(Center(l.Box)-Center(box))<100*unit).ToArray();
            if(gem)
            {
                string[] levels=below.Where(r=>Regex.IsMatch(r.Name,@"^LEVEL \d{1,2}$") && r.Confidence>=65).Select(r=>r.Name).Distinct().ToArray();
                if(levels.Length==1)key=Key(raw+levels[0]);
                if(levels.Length!=1 || !index.ContainsKey(key))
                {found.Add(new(box,SourceKind.Title,raw,null,null));continue;}
            }
            var choices=index[key];
            var stack=rows.FirstOrDefault(r=>r.Words.Length>0 && r.Box.MidY>box.Bottom && r.Box.MidY<box.Bottom+74*unit &&
                       Math.Abs(Center(r.Box)-Center(box))<65*unit && Book.Clean(r.Text).StartsWith("STACK SIZE"));
            bool title=stack!=null || (line.Count==null && (box.H>=14*unit || gem || below.Any(l=>l.Name=="RUNE")));
            if(choices.All(q=>q.Stash))
            {
                if(choices[0].Feed=="PrecursorTablets")
                {
                    var rarity=lines.Where(l=>Math.Abs(l.Box.MidY-box.MidY)<unit*66 && Math.Abs(Center(l.Box)-Center(box))<70*unit)
                        .Select(l=>l.Name).Where(x=>x.StartsWith("RARITY ")).ToArray();
                    choices=choices.Where(q=>rarity.Contains("RARITY "+Book.Clean(q.Variant))).ToArray();
                }
                else
                {
                    choices=choices.Where(q=>q.Base!="" && below.Any(l=>l.Box.MidY<box.Bottom+42*unit && Key(l.Name)==Key(q.Base))).ToArray();
                    if(choices.Length==0)continue; // do not appraise a rare from its base
                    bool corrupt=lines.Any(l=>l.Name=="CORRUPTED" && l.Box.MidY>box.Bottom &&
                        l.Box.MidY<box.Bottom+800*unit && Math.Abs(Center(l.Box)-Center(box))<36*unit);
                    choices=choices.Where(q=>q.Corrupted==corrupt).ToArray();
                }
            }
            var quote=choices.Length==1?choices[0]:null;
            int? qty=line.Count;
            if(stack!=null)
            {
                qty=stack.Confidence>=80?ReadRatio(stack.Text):null;
                qty??=readStack?.Invoke(stack.Box);
            }
            else if(quote?.Stash==true || quote?.Feed=="Essences" && !title || gem) qty??=1;
            // A weak one-word reading must be supported by the exchange or the item tooltip.
            if(line.Confidence<50 && stack==null && !lines.Any(l=>l.Name=="CURRENCY EXCHANGE"))continue;
            found.Add(new(box,title?SourceKind.Title:SourceKind.Row,quote?.Name??raw,quote,qty));
        }
        return found;
    }

    public static Result Scan(Frame frame,Book book,Ocr? ocr,IconIndex icons,CancellationToken token=default,Contrast profile=Contrast.Auto)
    {
        float unit=Scale(frame.W,frame.H);
        token.ThrowIfCancellationRequested();
        var trace=new ScanTrace();
        var runes=new List<RuneRow>();
        var rewards=ocr==null?new List<Hit>():Rewards.Find(frame,book,ocr,token,profile,trace,runes);
        token.ThrowIfCancellationRequested();
        // Keep tooltip OCR even with a parchment open. A hovered icon may cover the quantity.
        var rows=ocr?.Screen(frame,profile switch{Contrast.Dim=>3,Contrast.Bright=>1,_=>2})??[];
        token.ThrowIfCancellationRequested();
        var hits=FromRows(book,rows,unit,rect=>ocr?.Stack(frame,rect));
        bool exchange=rows.Any(r=>Book.Clean(r.Text)=="CURRENCY EXCHANGE");
        var panels=rewards.Count>=2 && !exchange ? [] : Cards.Locate(frame);
        if(panels.Count>0)
        {
            float left=panels.Min(p=>p.X),right=left+panels[0].W*3.1f;
            hits.RemoveAll(h=>h.Box.Right>left-10 && h.Box.X<right && h.Box.MidY>panels.Min(p=>p.Y)-20 && h.Box.MidY<panels.Max(p=>p.Bottom)+20);
            hits.AddRange(Cards.Read(frame,panels,book,ocr,icons,token));
            exchange=false;
        }
        foreach(var reward in rewards)
        {
            hits.RemoveAll(h=>h.Box.Overlaps(reward.Box));hits.Add(reward);
        }
        var grids=icons.Find(frame,book,exchange,token);
        foreach(var cell in grids)
        {
            token.ThrowIfCancellationRequested();
            if(panels.Any(b=>b.Overlaps(cell.Box)))continue;
            int index=hits.FindIndex(h=>(h.Source==SourceKind.Title || h.Source==SourceKind.Row && h.Quantity==null && h.Box.MidY<cell.Box.Y)
                && h.Picture!="" && h.Picture==cell.Picture &&
                (cell.Source==SourceKind.Exchange || Math.Abs(Center(h.Box)-Center(cell.Box))<cell.Box.W*.78f && h.Box.MidY<cell.Box.Y));
            if(index>=0 && !hits.Any(h=>h.Selected && h.Picture==cell.Picture))
            {
                var top=hits[index] with{Source=SourceKind.Title};
                if(cell.Source==SourceKind.Exchange && top.Quantity==null)top=top with{Quantity=1};
                if(top.Quantity==null && cell.Source==SourceKind.Cell)top=top with{Quantity=ocr?.Digits(frame,cell.Box)};
                hits[index]=top;
                hits.Add(cell with{Selected=true,Name=top.Name,Quote=top.Quote,Quantity=top.Quantity});
            }
            else
            {
                int? qty=cell.Source==SourceKind.Exchange ? 1 : cell.Quote!=null ? ocr?.Digits(frame,cell.Box) : null;
                hits.Add(cell with{Quantity=qty});
            }
        }
        if(ocr!=null){
            var gems=icons.GemHeaders(frame,book,ocr,token);
            // Generic grid matches in this panel cannot resolve gem levels.
            if(gems.Count>0){
                float u=frame.H/1157f;
                hits.RemoveAll(h=>h.Source==SourceKind.Cell && h.Box.X<640*u && h.Box.MidY>=200*u && h.Box.MidY<805*u);
                hits.AddRange(gems);
            }
        }
        if(ocr!=null && hits.Count==0 && panels.Count==0 && !exchange){
            token.ThrowIfCancellationRequested();
            trace.Retries++;
            var alternate=ocr.Screen(frame,profile==Contrast.Auto?1:2);
            hits.AddRange(FromRows(book,alternate,unit,rect=>ocr.Stack(frame,rect)));
            if(hits.Count>0)rows=alternate;
        }
        var agreed=Runeshapes.Agree(runes);
        string? message=ocr==null?"OCR unavailable. Check the OCR folder and Visual C++ x64 runtime.":
            book.Count==0?"Waiting for league prices…":
            hits.Count==0 && agreed.Count==0?"No clear match. Hover an item and scan again.":
            hits.Count>0 && hits.All(h=>h.Quote==null)?"Tier unclear. Hover the item and scan again.":null;
        return new(frame.W,frame.H,book.League,hits,message){Runes=agreed,QuestLines=rows.Where(r=>r.Box.X>frame.W*.55 && r.Confidence>65 && Regex.IsMatch(r.Text,"defeated|quest complete|slain|reward claimed",RegexOptions.IgnoreCase)).Take(8).Select(r=>r.Text).ToArray(),Info=trace.Summary(hits,rows.Count,exchange)};
    }
    public static float Scale(int w,int h)=>Math.Clamp(Math.Min(h/1080f,w/1680f),.58f,3.8f);
}

public static class UpdatePrices
{
    // Only reprice a confirmed identity. Discard any change of variant, tier or league.
    public static Result Reprice(this Result scan,Book market)
    {
        if(scan.League!=market.League)return scan;
        List<Hit> next=[];
        bool changed=false;
        foreach(var hit in scan.Hits)
        {
            Hit add=hit;
            if(hit.Quote is {} old && market.Names.TryGetValue(old.Title,out var candidates))
            {
                var match=candidates.Where(q=>q.Key==old.Key && q.Variant==old.Variant && q.Corrupted==old.Corrupted &&
                    q.Base==old.Base && q.At>old.At).Take(2).ToArray();
                if(match.Length==1){add=hit with{Quote=match[0]};changed=true;}
            }
            next.Add(add);
        }
        return changed?scan with{Hits=next}:scan;
    }
}
