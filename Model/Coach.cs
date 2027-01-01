using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace ExileAssist;
public sealed record Objective(int Id,int Act,int Stop,string Zone,string Action,string Bonus,int Mode,string Details="");
public sealed class Progress
{
    public int Cursor{get;set;}
    public int Furthest{get;set;}=-1;
    public bool Manual{get;set;}
    public int Level{get;set;}
    public HashSet<int> Done{get;set;}=[];
    public HashSet<int> Visited{get;set;}=[];
}
public sealed class Coach
{
    static Objective[] Read()
    {
        using var file=new StreamReader(typeof(Coach).Assembly.GetManifestResourceStream("Campaign.txt")!);
        List<Objective> all=[];int visit=0;
        while(file.ReadLine() is {} line){
            var r=line.Split('|');if(r.Length!=3)throw new InvalidDataException(line);
            foreach(var part in r[2].Split(';')){
                var p=part.TrimStart('+','*').Split('#');
                all.Add(new(all.Count,int.Parse(r[0]),visit,r[1],p[0],p.Length>1?p[1]:"",part[0]=='*'?2:part[0]=='+'?1:0,p.Length>2?p[2]:""));
            }
            visit++;
        }
        return all.ToArray();
    }
    public static readonly Objective[] All=Read();
    public static readonly string[] Modes=["Speedrun","Recommended","Completionist"];
    public int RewardSchema{get;set;}=1;
    public static Objective[] Rewards(int act)=>All.Where(o=>o.Act==act&&o.Bonus!="").ToArray();
    public int Missing(int act)=>Rewards(act).Count(o=>!P.Done.Contains(o.Id));
    public string Profile{get;set;}="Guest";
    public Dictionary<string,Progress> Saves{get;set;}=new(){{"Guest",new()}};
    public string ManualPath{get;set;}="";
    public int Mode{get;set;}=1;
    public bool Enabled{get;set;}=true;
    public int Size{get;set;}=1;
    public int Opacity{get;set;}=1;
    public int Bar{get;set;}
    public bool Hints{get;set;}
    public string Zone="",Log="Waiting for log",Candidate="",Hint="";
    public bool SaveError,Paused;
    bool unread;
    public int Revision;
    [System.Text.Json.Serialization.JsonIgnore] public Progress P=>Saves[Profile];
    [System.Text.Json.Serialization.JsonIgnore] public Objective Current=>All[P.Cursor];
    public IEnumerable<Objective> Route()=>All.Where(o=>o.Mode<=Mode);
    public static Coach Load(string path)
    {
        if(!File.Exists(path))return new();
        try{
            var json=File.ReadAllText(path);
            var x=JsonSerializer.Deserialize<Coach>(json)!;
            using var doc=JsonDocument.Parse(json);
            if(!doc.RootElement.TryGetProperty(nameof(RewardSchema),out _)){
                // v0.8.3 stored positional IDs. Two new tasks follow Blind Beast
                // in the same stop. Preserve all profiles, including skipped acts.
                static int Upgrade(int id)=>id>=106?id+2:id;
                foreach(var p in x.Saves.Values){
                    p.Cursor=Upgrade(p.Cursor);
                    p.Done=p.Done.Select(Upgrade).ToHashSet();
                }
            }
            if(x.Mode is <0 or >2 || x.Size is <0 or >2 || x.Opacity is <0 or >2 || x.Bar is <0 or >2 ||
                x.ManualPath==null || !x.Saves.ContainsKey(x.Profile)||x.Saves.Values.Any(p=>p.Cursor<0||p.Cursor>=All.Length||p.Done==null||p.Visited==null))
                throw new InvalidDataException();
            return x;
        }catch{return new(){SaveError=true,unread=true};}
    }
    public void Save(string path)
    {
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Never replace progress that could not be read.
            if(unread && File.Exists(path))File.Move(path,path+".unreadable",true);
            unread=false;
            File.WriteAllText(path+".tmp",JsonSerializer.Serialize(this));File.Move(path+".tmp",path,true);
            SaveError=false;
        }catch{SaveError=true;}
    }
    public void Select(string name)
    {
        name=name.Trim();if(name.Length is 0 or >40)return;
        Profile=Saves.Keys.FirstOrDefault(k=>k.Equals(name,StringComparison.OrdinalIgnoreCase))??name;
        Saves.TryAdd(Profile,new());Zone=Hint="";Paused=false;Adjust();Revision++;
    }
    public void Adjust()
    {
        if(Current.Mode>Mode)P.Cursor=(Route().FirstOrDefault(x=>x.Id>P.Cursor)??Route().Last()).Id;
        Hint="";Revision++;
    }
    public void Jump(int id)
    {
        if(id<0||id>=All.Length||All[id].Mode>Mode)return;
        P.Manual=true;P.Cursor=id;Hint="";Paused=false;Revision++;
    }
    public void Move(int dir)
    {
        var r=Route().ToArray();Jump(r[Math.Clamp(Array.IndexOf(r,Current)+dir,0,r.Length-1)].Id);
    }
    public void Toggle(int id)
    {
        if(!P.Done.Add(id))P.Done.Remove(id);
        else if(P.Cursor==id){
            if(Upcoming() is {} open)Jump(open.Id);else Move(1);
        }
        Revision++;
    }
    [System.Text.Json.Serialization.JsonIgnore] public bool Away=>Zone!="" && Norm(Zone)!=Norm(Current.Zone) && !(Handin(Current) && P.Visited.Contains(Current.Stop));
    // One press ticks the step on screen.
    public bool Finish()
    {
        if(!Enabled||Paused||Away||P.Done.Contains(Current.Id))return false;
        Toggle(Current.Id);return true;
    }
    // The game log says when passive points arrive, so nobody has to tick those rewards.
    public void Claim(string zone)
    {
        if(!Enabled)return;
        var open=All.Where(o=>o.Bonus=="+2 passive pts" && !P.Done.Contains(o.Id) && P.Visited.Contains(o.Stop)).ToArray();
        // Books are used where they drop or in town, where the latest area is the likely source.
        var got=open.LastOrDefault(o=>Norm(o.Zone)==Norm(zone))??open.Where(o=>o.Act==Current.Act).MaxBy(o=>o.Stop);
        if(got==null)return;
        bool move=Current.Stop==got.Stop && Current.Id<=got.Id;
        foreach(var o in Route().Where(o=>o.Stop==got.Stop && o.Id<=got.Id && o.Mode==got.Mode))P.Done.Add(o.Id);
        if(move){P.Cursor=got.Id;if(Upcoming() is {} next)Jump(next.Id);}
        Hint="";Revision++;
    }
    Objective? Open(int after)=>Route().FirstOrDefault(x=>x.Id>after && !P.Done.Contains(x.Id));
    // Areas that can be done in any order.
    static readonly (string[] Zones,string Outside,string Name)[] Groups=[
        (["Mausoleum of the Praetor","Tomb of the Consort"],"Cemetery of the Eternals","either tomb"),
        (["Asala's Dream","Doryani's Dream","Tavakai's Dream"],"Corrupted Expanse","any of the three dreams")];
    // An area of the same group that has not been entered or confirmed yet.
    Objective? Skipped()
    {
        var zones=Groups.FirstOrDefault(g=>g.Zones.Contains(Current.Zone)).Zones;
        return zones==null?null:Route().FirstOrDefault(x=>zones.Contains(x.Zone) && x.Stop!=Current.Stop && !P.Visited.Contains(x.Stop) && !P.Done.Contains(x.Id));
    }
    // Areas the story never enters. Areas that guides disagree on are left out.
    static readonly HashSet<string> Side=["Mud Burrow","Freythorn","Trial of the Sekhemas","Venom Crypts","Trial of Chaos","The Azak Bog","The Molten Vault",
        "Kedge Bay","Journey's End","Eye of Hinekora","Halls of the Dead","Trial of the Ancestors","The Grand Arena","Blighted Crypt","Den of Pleasure"];
    public static bool Optional(Objective o)=>Side.Contains(o.Zone);
    public string Go(Objective o)=>(Optional(o)?"Optional: ":"Travel to ")+Place(o);
    // The next area of the main story.
    public Objective? Story()=>Skipped()??Route().FirstOrDefault(x=>x.Stop>Current.Stop && !Optional(x) && !P.Done.Contains(x.Id));
    public string Place(Objective o)
    {
        var (zones,_,name)=Groups.FirstOrDefault(g=>g.Zones.Contains(o.Zone));
        return zones!=null && Route().Where(x=>zones.Contains(x.Zone)).All(x=>!P.Visited.Contains(x.Stop) && !P.Done.Contains(x.Id))?name:o.Zone;
    }
    public Objective? Upcoming()
    {
        var next=Open(P.Cursor);
        return next?.Stop==Current.Stop?next:Skipped()??next;
    }
    // What follows the next step: another step in this area, or the area after it.
    public string Onward()
    {
        var next=Upcoming();bool here=next?.Stop==Current.Stop;
        if(here && Open(next!.Id) is {} third && third.Stop==Current.Stop)return third.Action;
        var area=Skipped()??Route().FirstOrDefault(x=>x.Stop>Current.Stop && !P.Done.Contains(x.Id));
        if(area==null)return "";
        // An optional area never hides the way on.
        if(!Optional(area) || Story() is not {} story)return Go(area);
        return here?$"{Place(story)} (optional: {area.Zone})":Go(story);
    }
    public string Next()
    {
        var n=Upcoming();
        return n==null?"Review your bonuses in F5":n.Stop==Current.Stop?n.Action:Go(n);
    }
    static string Plain(string s)=>Regex.Replace(s.Trim().ToLowerInvariant().Replace("’","'"),@"^the |[^a-z0-9]","");
    // Two areas are part of a stop with another name.
    public static string Norm(string s)=>Plain(s) switch{"dreadnoughtvanguard"=>"dreadnought","roothollow"=>"grimtangle",var key=>key};
    static bool Town(string key)=>key is "clearfellencampment" or "arduracaravan" or "zigguratencampment" or "kingsmarch" or "hideaway" or "allthatremains" or "corruptedexpanse";
    // Steps that start in an area and end with somebody in town.
    public static bool Handin(Objective o)=>!Town(Norm(o.Zone)) && Regex.IsMatch(o.Action,"in town|in the caravan|in Kingsmarch|them to Renly|hammer to Oswald|ingots to Dannig|to the Hideaway");
    public void Enter(string zone)
    {
        bool left=Town(Norm(Zone));
        string key=Norm(zone);
        if(key.Length==0 || key is "unknown" or "null" or "atlas" or "worldmap")return;
        if(Plain(zone)==Plain(Zone))return;
        Zone=zone;Hint="";Revision++;
        var found=Route().Where(o=>Norm(o.Zone)==key).ToArray();
        // Keep the guide up in campaign areas that the chosen route skips.
        Paused=!All.Any(o=>Norm(o.Zone)==key);
        if(found.Length==0)return;
        var here=Current;
        // Out of the latest area with something to hand in: say who gets it, without waiting for a tick.
        var hand=Route().FirstOrDefault(o=>o.Stop==P.Furthest && Handin(o) && !P.Done.Contains(o.Id));
        if(hand!=null && here.Stop<=hand.Stop && P.Visited.Contains(hand.Stop)){
            if(key==Norm(hand.Zone)){Jump(Route().First(o=>o.Stop==hand.Stop && !P.Done.Contains(o.Id)).Id);return;}
            if(found.Any(o=>o.Stop<hand.Stop)){
                // Back from town, so an optional item has had its chance. Go on with the story.
                Jump((here==hand && left && !Town(key) && hand.Mode>0?Story()??hand:hand).Id);return;
            }
        }
        // Back outside after one of several areas that can be done in any order. Send them to the next one.
        if(Groups.Any(g=>g.Zones.Contains(here.Zone) && Norm(g.Outside)==key) && Skipped() is {} other){Jump(other.Id);return;}
        // Prefer the next occurrence on revisits, but never skip an entire leg on a town portal.
        bool hub=Town(key);
        var visits=found.Select(o=>o.Stop).Distinct().ToArray();
        int stop=visits.Contains(here.Stop)?here.Stop:visits.FirstOrDefault(v=>v>P.Furthest,visits.Last());
        // The stop right after this one counts even if an earlier town trip already reached it.
        int after=Route().FirstOrDefault(x=>x.Stop>here.Stop)?.Stop??-1;
        if(P.Furthest>=0 && visits.Contains(after) && !visits.Contains(here.Stop))stop=after;
        else if(P.Furthest>=0 && (hub || visits.Length>1) && !visits.Contains(here.Stop)){
            int next=Route().FirstOrDefault(x=>x.Stop>Math.Max(here.Stop,P.Furthest))?.Stop??-1;
            if(hub && stop!=next && here.Act==found[0].Act)return;
            if(stop!=next && visits.Any(v=>v<=P.Furthest))stop=visits.Last(v=>v<=P.Furthest);
        }
        P.Visited.Add(stop);P.Furthest=Math.Max(P.Furthest,stop);
        if(here.Stop==stop && !P.Done.Contains(here.Id))return;
        var tasks=found.Where(x=>x.Stop==stop).ToArray();
        var open=tasks.FirstOrDefault(x=>!P.Done.Contains(x.Id));
        Jump((open??Route().FirstOrDefault(o=>o.Stop>stop && !P.Done.Contains(o.Id))??tasks.Last()).Id);
    }
    public void Observe(IEnumerable<string> lines)
    {
        if(!Hints||Paused||!Enabled||Norm(Zone)!=Norm(Current.Zone))return;
        // Words such as defeat and quest are in every message, so they say nothing about this step.
        const string common="defeated questcompleted questfinished slain rewardclaimed";
        var words=Current.Action.Split(' ').Select(Norm).Where(w=>w.Length>=5 && !common.Contains(w)).ToArray();
        // Short names such as Nero or Tor Gul only count as whole words.
        var names=Regex.Matches(Current.Action,@"(?<=\s)[A-Z][a-z]{2,3}\b").Select(m=>m.Value).Where(n=>n is not ("The" or "King")).ToArray();
        foreach(var line in lines){
            string s=Norm(line);
            if(s.Length<6 || !words.Any(s.Contains) && !names.Any(n=>Regex.IsMatch(line,$@"\b{n}\b",RegexOptions.IgnoreCase)))continue;
            if(!Regex.IsMatch(s,"defeated|questcomplete|questcompleted|questfinished|slain|rewardclaimed"))continue;
            Hint="Possible completion   ·   F4 to confirm";Revision++;return;
        }
    }
}
public sealed class LogReader
{
    static readonly Regex Scene=new(@"\[SCENE\]\s+Set Source \[([^\]]+)\]",RegexOptions.Compiled);
    static readonly Regex Entry=new(@"^:\s*You have entered (.+?)\.?$",RegexOptions.Compiled);
    static readonly Regex Level=new(@"^:\s*([\p{L}\p{N}_-]{1,40}) \([^)]+\) (?:is now level|has reached level) (\d{1,3})\.?$",RegexOptions.Compiled);
    static readonly Regex Points=new(@"^:\s*You have received \d+ Passive Skill Points?\.?$",RegexOptions.Compiled);
    static readonly Regex Gen=new("Generating level [0-9]+ area \"([^\"]+)\"",RegexOptions.Compiled);
    static readonly Dictionary<string,string> Codes=new(){
        ["G1_1"]="The Riverbank",["G1_2"]="Clearfell",["G1_3"]="Mud Burrow",["G1_4"]="The Grelwood",
        ["G1_5"]="The Red Vale",["G1_6"]="The Grim Tangle",["G6_2"]="Asala's Dream"};
    public record Batch(string? Zone,string Candidate,int Level,string Status,string[]? Claims=null);
    string file="";byte[] left=[];
    long pos;
    DateTime created;
    public Batch Tail(string path,string profile)
    {
        try{
            if(string.IsNullOrEmpty(path))return new(null,"",0,"F8 · Select Client.txt");
            using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            var stamp=File.GetCreationTimeUtc(path);
            bool reset=file!=path || OperatingSystem.IsWindows() && stamp!=created || f.Length<pos || f.Length-pos>2097152;
            if(reset){pos=Math.Max(0,f.Length-2097152);left=[];file=path;created=stamp;}
            f.Position=pos;
            var buf=new byte[Math.Clamp(f.Length-pos,0,2097152)];
            f.ReadExactly(buf);pos=f.Position;
            if(left.Length!=0)buf=[..left,..buf];
            int split=Array.LastIndexOf(buf,(byte)10)+1;
            left=buf.Length-split<8192?buf[split..]:[];
            var lines=Encoding.UTF8.GetString(buf,0,split).Split('\n');
            string? zone=null;string candidate="";int level=0;List<string> claims=[];
            for(int i=reset && f.Position>buf.Length?1:0;i<lines.Length-1;i++){
                string l=lines[i].TrimEnd();if(l.Length>4096)continue;
                int end=l.IndexOf("] ",StringComparison.Ordinal);if(end<0)continue;
                var msg=l[(end+2)..];
                if(msg.StartsWith("[SCENE]") && Scene.Match(msg) is {Success:true} s){
                    string area=s.Groups[1].Value;
                    if(area is not ("(null)" or "(unknown)" or "Atlas" or "WorldMap") && !Regex.IsMatch(area,@"^Act \d+$"))zone=area;
                }else if(msg.StartsWith("Generating level") && Gen.Match(msg) is {Success:true} g){
                    // Other codes are internal names. The scene line that follows has the real one.
                    if(Codes.TryGetValue(g.Groups[1].Value,out var name))zone=name;
                }else if(msg.StartsWith(':')){
                    // Older lines may belong to another character.
                    if(!reset && Points.IsMatch(msg))claims.Add(zone??"");
                    if(Entry.Match(msg) is {Success:true} e)zone=e.Groups[1].Value;
                    if(Level.Match(msg) is {Success:true} m){
                        candidate=m.Groups[1].Value;
                        if(candidate.Equals(profile,StringComparison.OrdinalIgnoreCase) && int.TryParse(m.Groups[2].Value,out int v) && v is >=1 and <=100)level=v;
                    }
                }
            }
            return new(zone,candidate,level,"Connected",claims.ToArray());
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){
            return new(null,"",0,"Cannot read log");
        }
    }
}
