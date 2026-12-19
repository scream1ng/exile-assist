namespace ExileAssist;

public enum Contrast { Auto, Dim, Bright }
public sealed record ScanInfo(string Screen,int Rows,int Matched,int Retries,string[] Details)
{
    public static readonly ScanInfo Empty=new("No scan yet",0,0,0,[]);
}
public sealed class ScanTrace
{
    public int Retries;
    public readonly List<(float Mid,string Detail,bool Matched)> Lines=[];
    public void Record(float mid,float height,string raw,Quote? item,int quantity)
    {
        int i=Lines.FindIndex(l=>Math.Abs(l.Mid-mid)<height*.45f);
        if(i>=0 && (Lines[i].Matched || item==null))return;
        var text=raw.Trim();
        if(text.Length==0)return;
        if(text.Length>44)text=text[..43]+"…";
        var row=(mid,item==null?"?   "+text:"  "+quantity+"× "+item.Name,item!=null);
        if(i<0)Lines.Add(row);else Lines[i]=row;
    }
    public ScanInfo Summary(List<Hit> hits,int rows,bool exchange)
    {
        var items=hits.Where(h=>!h.Selected).ToArray();
        bool Any(SourceKind kind)=>items.Any(h=>h.Source==kind);
        string screen=Any(SourceKind.Reward)?"Runeshape":Any(SourceKind.GemHeader)?"Gem stash":
            Any(SourceKind.Card)||Any(SourceKind.Exchange)||exchange?"Exchange":
            Any(SourceKind.Cell)?"Inventory / grid":Any(SourceKind.Title)?"Tooltip":"General";
        var detail=Lines.OrderBy(l=>l.Matched).ThenBy(l=>l.Mid).Select(l=>l.Detail);
        return new(screen,rows,items.Count(x=>x.Quote!=null),Retries,
            (screen=="Runeshape" || items.Length==0?detail:items.Select(x=>x.Name)).Distinct().Take(5).ToArray());
    }
}
public sealed partial class Renderer
{
    public bool Highlight=true;
    public Contrast Calibration=Contrast.Auto;
    public ScanInfo LastScan=ScanInfo.Empty;
    public int Minimum; // 0 off, 1 exalted, 2 chaos, 3 divine
    public int Multiple=1;
    public string FloorLabel=>Minimum==0?"Show all":Multiple+" "+((CurrencyMode)(Minimum-1));
    public bool Passes(Hit hit,DateTimeOffset now)
    {
        if(Minimum==0 || hit.Value(now) is not decimal total || hit.Quote is not {} q)return true;
        decimal? rate=Minimum switch{1=>q.ExaltedRate,2=>1m,3=>q.DivineRate,_=>null};
        // Keep unclear prices visible, including missing conversion rates.
        return !(rate>0) || total>=Multiple*rate;
    }
    public string[] Preferences()=>[Minimum.ToString(),Multiple.ToString(),Highlight.ToString(),Calibration.ToString()];
    public void Restore(string[] lines)
    {
        if(lines.Length!=4)return;
        if(int.TryParse(lines[0],out var m)&&m is >=0 and <=3)Minimum=m;
        if(int.TryParse(lines[1],out var n)&&n is >=1 and <=999)Multiple=n;
        if(bool.TryParse(lines[2],out var h))Highlight=h;
        if(Enum.TryParse<Contrast>(lines[3],out var profile)&&Enum.IsDefined(profile))Calibration=profile;
    }
}
