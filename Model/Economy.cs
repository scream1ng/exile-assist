using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ExileAssist;

public sealed record Quote(string Feed, string Id, string Name, string Art, string Base, string Variant,
    bool Corrupted, decimal? Chaos, DateTimeOffset At)
{
    public decimal? DivineRate{get;init;}
    public decimal? ExaltedRate{get;init;}
    public bool Stash=>Feeds.Stash.Contains(Feed);
    public string Key=>Feed+"/"+Id;
    public string Title{get;}=Book.Clean(Name);
}
public sealed record ExchangeRates(decimal? DivineChaos,decimal? ChaosExalted,DateTimeOffset Checked)
{
    public bool Expired(DateTimeOffset now)=>now-Checked>TimeSpan.FromHours(24)||Checked>now.AddMinutes(10);
    public bool Cached(DateTimeOffset now)=>now-Checked>=TimeSpan.FromHours(1);
    public static ExchangeRates? From(Book book){
        var q=book.Items.FirstOrDefault(q=>q.Feed=="Currency" && q.At!=DateTimeOffset.MinValue);
        if(q==null)return null;
        decimal? divine=q.DivineRate is >0?q.DivineRate:null;
        decimal? exalt=q.ExaltedRate is >0?1m/q.ExaltedRate:null;
        return new(divine,exalt,q.At);
    }
}
public sealed class Book
{
    public readonly string League;
    public readonly Quote[] Items;
    public readonly ExchangeRates? Rates;
    public readonly Dictionary<string,Quote[]> Names,Images;
    public readonly Dictionary<string,Quote[]> CompactNames;
    public readonly HashSet<string> FirstWords;
    public readonly int Count;
    public Book(string league,IEnumerable<Quote> items)
    {
        League=league;Items=items.ToArray();
        Rates=ExchangeRates.From(this);
        Names=Items.GroupBy(x=>x.Title).ToDictionary(g=>g.Key,g=>g.ToArray());
        Images=Items.Where(x=>x.Art!="").GroupBy(x=>x.Art).ToDictionary(g=>g.Key,g=>g.ToArray());
        CompactNames=Items.GroupBy(x=>x.Title.Replace(" ","")).ToDictionary(g=>g.Key,g=>g.ToArray());
        FirstWords=Names.Keys.Select(x=>x.Split(' ')[0]).ToHashSet();
        Count=Items.Select(i=>i.Feed).Distinct().Count();
    }
    public static string Clean(string? raw)
    {
        if(string.IsNullOrWhiteSpace(raw))return "";
        var s=new StringBuilder();
        foreach(var ch in raw.Normalize(NormalizationForm.FormKC))
        {
            if(char.IsLetterOrDigit(ch))s.Append(char.ToUpperInvariant(ch));
            else if(ch is not ('\'' or '’' or '‘' or '`') && s.Length>0 && s[^1]!=' ')s.Append(' ');
        }
        return s.ToString().TrimEnd();
    }
    public static string Amount(decimal? value)
    {
        if(!value.HasValue || value<=0)return "—";
        if(value<.01m)return "<0.01";
        return value.Value.ToString(value>=1000?"#,0":value>=100?"0.#":"0.##",CultureInfo.InvariantCulture);
    }
    public static bool Usable(Quote q,DateTimeOffset now)=>q.Chaos>0 && now-q.At<=TimeSpan.FromHours(24) && q.At<=now.AddMinutes(10);
    public static string Age(Quote q,DateTimeOffset now)=>q.At!=DateTimeOffset.MinValue && (now-q.At).TotalHours>=1 ?
        (now-q.At).TotalHours>24?"old":(int)(now-q.At).TotalHours+"h" : "";
}
public static class Feeds
{
    public const string DefaultLeague="Conquerors of Wraeclast";
    public static readonly string[] Exchange=["Runes","Currency","Essences","Fragments","Abyss","UncutGems",
        "LineageSupportGems","SoulCores","Idols","Ritual","Expedition","Delirium","Breach","Verisium","Forgemarks"];
    public static readonly string[] Stash=["UniqueWeapons","UniqueArmours","UniqueAccessories","UniqueFlasks",
        "UniqueCharms","UniqueJewels","UniqueSanctumRelics","UniqueTablets","PrecursorTablets"];
    public static readonly string[] All=[..Exchange,..Stash];
    public static string Url(string league,string name)
    {
        const string root="https://poe.ninja/poe2/api/economy/";
        if(name=="Leagues")return root+"leagues";
        if(!All.Contains(name) || !ValidLeague(league))throw new ArgumentException("Unknown league or feed.");
        return root+(Stash.Contains(name)?"stash/current/item":"exchange/current")+"/overview?league="+Uri.EscapeDataString(league)+"&type="+name;
    }
    public static bool ValidLeague(string? s)=>!string.IsNullOrWhiteSpace(s) && s.Length<=80 && s.All(c=>!char.IsControl(c));
    public static string[] Leagues(byte[] data)
    {
        using var doc=JsonDocument.Parse(data);
        var result=doc.RootElement.EnumerateArray().Select(i=>Str(i,"id")).Where(ValidLeague).Distinct().ToArray();
        if(result.Length==0)throw new InvalidDataException("Empty league list");
        return result;
    }
    static string Str(JsonElement e,string field)=>e.TryGetProperty(field,out var v) && v.ValueKind==JsonValueKind.String ? v.GetString()??"" : "";
    static decimal? Pos(JsonElement e,string field)=>e.ValueKind==JsonValueKind.Object && e.TryGetProperty(field,out var v)
        && v.ValueKind==JsonValueKind.Number && v.TryGetDecimal(out var price) && price>0 && price<1_000_000_000m?price:null;
    public static Quote[] Parse(string feed,byte[] data,DateTimeOffset date)
    {
        if(!All.Contains(feed))throw new ArgumentException("Unknown feed");
        using var doc=JsonDocument.Parse(data);
        var d=doc.RootElement;
        var core=d.GetProperty("core");
        string primary=Str(core,"primary");
        decimal? chaos=primary=="chaos"?1:primary.Length>0 && core.TryGetProperty("rates",out var rates)?Pos(rates,"chaos"):null;
        if(chaos is null)throw new InvalidDataException("Unknown Chaos conversion");
        decimal? Rate(string name)=>primary==name?1:core.TryGetProperty("rates",out var r)?Pos(r,name):null;
        var lines=d.GetProperty("lines").EnumerateArray().ToArray();
        var result=new List<Quote>();
        if(Exchange.Contains(feed))
        {
            var values=new Dictionary<string,decimal?>();
            foreach(var line in lines)
            {
                string id=Str(line,"id");
                if(id.Length==0 || !values.TryAdd(id,Pos(line,"primaryValue")))throw new InvalidDataException("Duplicate price ID");
            }
            foreach(var item in d.GetProperty("items").EnumerateArray())
            {
                string id=Str(item,"id");
                decimal? value=values.GetValueOrDefault(id)*chaos;
                if(id=="chaos" && value>0)value=1;
                result.Add(new(feed,id,Str(item,"name"),Str(item,"image"),"","",false,value,date));
            }
        }
        else foreach(var line in lines)
        {
            string id=Str(line,"itemId");
            result.Add(new(feed,id,Str(line,"name"),Str(line,"icon"),Str(line,"baseType"),Str(line,"variant"),
                line.TryGetProperty("corrupted",out var flag)&&flag.ValueKind==JsonValueKind.True,Pos(line,"primaryValue")*chaos,date));
        }
        if(result.Count is 0 or >50000 || result.Any(q=>q.Id==""|| q.Title==""||q.Name.Length>250)
            || result.All(q=>q.Chaos is null))throw new InvalidDataException("Incomplete response");
        return result.Select(q=>q with{DivineRate=chaos/Rate("divine"),ExaltedRate=chaos/Rate("exalted")}).ToArray();
    }
}
public record Page(string League,string Category, DateTimeOffset Checked, DateTimeOffset Next, string? ETag, byte[] Data);
public sealed class Market : IDisposable
{
    readonly string directory;
    readonly HttpClient client;
    readonly Dictionary<string,Quote[]> groups=new();
    readonly Dictionary<string,Page> pages=new();
    readonly Dictionary<string,DateTimeOffset> retry=new();
    readonly SemaphoreSlim gate=new(1,1);
    readonly object sync=new();
    public readonly string League;
    public DateTimeOffset RetryAfter{get;private set;}
    public string[] Choices{get;private set;}=[Feeds.DefaultLeague,"Standard","Hardcore"];
    public volatile Book Snapshot;
    // An unpriced fallback carries item identities only while a new league is loading.
    static readonly Lazy<Quote[]> known=new(()=>{
        using var s=typeof(Book).Assembly.GetManifestResourceStream("FirstRun.json");
        var pages=JsonSerializer.Deserialize<Page[]>(s!)!;
        return pages.Where(p=>p.Category!="Leagues").SelectMany(p=>Feeds.Parse(p.Category,p.Data,p.Checked))
             .Select(q=>q with{Chaos=null,At=DateTimeOffset.MinValue}).ToArray();
    });
    public Book ForScan()
    {
        var priceBook=Snapshot;
        if(priceBook.Count==Feeds.All.Length)return priceBook;
        var present=priceBook.Items.Select(x=>x.Feed).ToHashSet();
        return new Book(League,priceBook.Items.Concat(known.Value.Where(i=>!present.Contains(i.Feed))));
    }
    public string Status{get;private set;}="Loading market";
    public event Action? Changed;
    public Market(string cacheRoot,string league,HttpMessageHandler? handler=null,bool seed=true)
    {
        if(!Feeds.ValidLeague(league))throw new ArgumentException("Invalid league.");
        League=league;
        directory=Path.Combine(cacheRoot,Convert.ToHexString(Encoding.UTF8.GetBytes(league)));
        client=new(handler??new HttpClientHandler{AutomaticDecompression=DecompressionMethods.All,AllowAutoRedirect=false,UseCookies=false});
        client.Timeout=TimeSpan.FromSeconds(18);
        client.MaxResponseContentBufferSize=15*1024*1024;
        string? contact=Environment.GetEnvironmentVariable("EXILEASSIST_PUBLIC_CONTACT");
        string version=System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3)??"0";
        string agent="ExileAssist-F9/"+version+" (+https://github.com/scream1ng/exile-assist/issues)";
        if(contact!=null && Regex.IsMatch(contact,@"^[a-zA-Z0-9@._+:/\-]{4,115}\z"))agent+=" (contact "+contact+")";
        client.DefaultRequestHeaders.UserAgent.ParseAdd(agent);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        Snapshot=new(league,[]);
        if(seed && league==Feeds.DefaultLeague)
        {
            using var stream=typeof(Book).Assembly.GetManifestResourceStream("FirstRun.json");
            if(stream!=null)foreach(var pg in JsonSerializer.Deserialize<Page[]>(stream)??[])TryRead(pg with{Next=pg.Checked},league,pg.Category);
        }
        foreach(string category in Feeds.All.Prepend("Leagues"))
        {
            try
            {
                string path=Path.Combine(directory,category+".json");
                if(File.Exists(path) && new FileInfo(path).Length<=22*1024*1024 && JsonSerializer.Deserialize<Page>(File.ReadAllBytes(path)) is {} pg)
                    TryRead(pg,league,category);
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException or ArgumentException){}
        }
        Publish();
    }
    void TryRead(Page p,string league,string key)
    {
        try
        {
            if(p.League!=league||p.Category!=key||p.Checked>DateTimeOffset.UtcNow.AddMinutes(10)||p.Next>p.Checked.AddDays(2)
               || pages.TryGetValue(key,out var current) && current.Checked>p.Checked || p.Data==null)return;
            Use(p);
        }catch(Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException or KeyNotFoundException or ArgumentException){}
    }
    void Use(Page p)
    {
        if(p.Category=="Leagues")Choices=Feeds.Leagues(p.Data);
        else groups[p.Category]=Feeds.Parse(p.Category,p.Data,p.Checked);
        pages[p.Category]=p;
    }
    void Publish()
    {
        Snapshot=new(League,groups.Values.SelectMany(g=>g));
        int stale=groups.Values.Count(g=>DateTimeOffset.UtcNow-g[0].At>=TimeSpan.FromHours(1));
        Status=$"{groups.Count}/{Feeds.All.Length} categories"+(stale==0?"":$" · {stale} older than 1h")+
              (retry.Count>0?" · retry pending":"");
    }
    static string? Tag(string? tag)=>string.IsNullOrWhiteSpace(tag)||tag.Length>200 || tag.Any(char.IsControl)?null:tag;
    void Persist(Page p)
    {
        try
        {
            Directory.CreateDirectory(directory);
            string path=Path.Combine(directory,p.Category+".json");
            string tmp=path+".tmp";
            File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(p));
            File.Move(tmp,path,true);
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
    }
    async Task One(string key,CancellationToken cancel)
    {
        Page? last;
        var now=DateTimeOffset.UtcNow;
        lock(sync)
        {
            pages.TryGetValue(key,out last);
            if(now<RetryAfter || retry.GetValueOrDefault(key)>now || last?.Next>now)return;
        }
        try
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,Feeds.Url(League,key));
            if(Tag(last?.ETag) is {} etag)request.Headers.TryAddWithoutValidation("If-None-Match",etag);
            using var res=await client.SendAsync(request,cancel).ConfigureAwait(false);
            if((int)res.StatusCode==429 || (int)res.StatusCode==503 || (int)res.StatusCode==403)
            {
                var until=res.Headers.RetryAfter?.Date??now+(res.Headers.RetryAfter?.Delta??TimeSpan.FromMinutes(15));
                lock(sync)RetryAfter=until>now.AddHours(24)?now.AddHours(24):until;
                throw new HttpRequestException("Busy");
            }
            byte[] bytes=res.StatusCode==HttpStatusCode.NotModified && last!=null ? last.Data :
                await res.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync(cancel).ConfigureAwait(false);
            var stamp=DateTimeOffset.UtcNow;
            var life=res.Headers.CacheControl?.MaxAge??TimeSpan.Zero;
            if(life<TimeSpan.FromHours(1))life=TimeSpan.FromHours(1);
            if(life>TimeSpan.FromHours(24))life=TimeSpan.FromHours(24);
            string? nextTag=res.Headers.TryGetValues("ETag",out var tags)?Tag(tags.FirstOrDefault()):res.StatusCode==HttpStatusCode.NotModified?last?.ETag:null;
            var pg=new Page(League,key,stamp,stamp+life,nextTag,bytes);
            cancel.ThrowIfCancellationRequested();
            lock(sync)
            {
                Use(pg);
                retry.Remove(key);
                Publish();
            }
            if(res.Headers.CacheControl?.NoStore!=true)Persist(pg);
            Changed?.Invoke();
        }
        catch(Exception e)when(!cancel.IsCancellationRequested && e is not OutOfMemoryException)
        {
            lock(sync){retry[key]=now.AddMinutes(10);Publish();}
            Changed?.Invoke();
        }
    }
    public async Task Refresh(CancellationToken stop)
    {
        // A single refresh pipeline also serves repeated F9 requests.
        await gate.WaitAsync(stop).ConfigureAwait(false);
        try
        {
            var options=new ParallelOptions{MaxDegreeOfParallelism=2,CancellationToken=stop};
            await Parallel.ForEachAsync(Feeds.All.Prepend("Leagues"),options,async (name,token)=>await One(name,token)).ConfigureAwait(false);
        }
        finally{gate.Release();}
    }
    public void Dispose()=>client.Dispose();
}
