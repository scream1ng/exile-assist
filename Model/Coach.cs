using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace ExileAssist;
public sealed record Objective(int Id,int Act,int Stop,string Zone,string Action,string Bonus,int Mode,string Details="",string How="")
{
    // One action per line. The reward belongs to the last line.
    public string[] Lines{get;init;}=[Action];
    public int RewardLine=>Lines.Length-1;
    // Already said by the step above it.
    public bool Folded{get;init;}
}
public sealed class Progress
{
    public int Cursor{get;set;}
    // Act 4: what the player is probably carrying, and which town visits are behind them.
    public HashSet<string> Bag{get;set;}=[];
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
            var r=line.Split('|');if(r.Length is not (3 or 4))throw new InvalidDataException(line);
            foreach(var part in r[2].Split(';')){
                var p=part.TrimStart('+','*','-').Split('#');
                var lines=p[0].TrimStart('=').Split('~');
                all.Add(new(all.Count,int.Parse(r[0]),visit,r[1],string.Join(". ",lines),p.Length>1?p[1]:"",part[0]=='-'?3:part[0]=='*'?2:part[0]=='+'?1:0,p.Length>2?p[2]:"",r.Length>3?r[3]:""){Lines=lines,Folded=p[0][0]=='='});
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
                x.ManualPath==null || !x.Saves.ContainsKey(x.Profile)||x.Saves.Values.Any(p=>p.Cursor<0||p.Cursor>=All.Length||p.Done==null||p.Visited==null||p.Bag==null))
                throw new InvalidDataException();
            // Older versions took the early visit to Ngakanu for the story one.
            foreach(var p in x.Saves.Values)if(p.Visited.Contains(At("Whakapanu Island")) && p.Visited.Contains(At("Ngakanu")) && !p.Visited.Contains(At("The Excavation"))){
                p.Visited.Remove(At("Ngakanu"));p.Furthest=p.Visited.Max();p.Bag.Add("fin");
                if(All[p.Cursor].Stop==At("Ngakanu"))p.Cursor=All.First(o=>o.Stop==p.Furthest).Id;
            }
            // A step that is no longer on the route.
            if(x.Current.Mode>x.Mode)x.Adjust();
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
    [System.Text.Json.Serialization.JsonIgnore] public bool Away=>Zone!="" && Norm(Zone)!=Norm(Current.Zone) && (Returning || !(Handin(Current) && P.Visited.Contains(Current.Stop)));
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
    Objective? Open(int after)=>Route().FirstOrDefault(x=>x.Id>after && !P.Done.Contains(x.Id) && !Past(x));
    // Trips from town that can be done in any order. Each ends in its second area.
    static readonly (string First,string Last)[][] Trips=[
        [("Keth","Buried Shrines"),("Mastodon Badlands","The Bone Pits"),("Valley of the Titans","The Titan Grotto")],
        [("Whakapanu Island","Singing Caverns"),("Shrike Island","Shrike Island"),("Abandoned Prison","Solitary Confinement")]];
    static int At(string zone)=>All.First(o=>o.Zone==zone).Stop;
    static bool In((string First,string Last) trip,int stop)=>stop>=At(trip.First) && stop<=At(trip.Last);
    bool Finished((string First,string Last) trip)=>P.Visited.Contains(At(trip.Last)) || Route().Where(o=>o.Stop==At(trip.Last)).All(o=>P.Done.Contains(o.Id));
    // Part of a finished trip that was done earlier than the list says.
    bool Past(Objective o)=>o.Stop!=Current.Stop && Trips.Any(s=>s.Any(t=>In(t,o.Stop) && !In(t,Current.Stop) && Finished(t))) ||
        Norm(Zone)=="kingsmarch" && o.Stop!=Current.Stop && P.Visited.Contains(o.Stop) && Islands.Any(t=>In(t,o.Stop) && Finished(t));
    // Act 4 by boat. Plunder's Point opens when Dannig has the map pieces of four of the others.
    static readonly (string First,string Last)[] Islands=[("Kedge Bay","Journey's End"),("Isle of Kin","Volcanic Warrens"),("Eye of Hinekora","Trial of the Ancestors"),
        ("Whakapanu Island","Singing Caverns"),("Shrike Island","Shrike Island"),("Abandoned Prison","Solitary Confinement"),("Plunder's Point","Plunder's Point")];
    static readonly string[] Pieces=["Kedge Bay","Isle of Kin","Whakapanu Island","Shrike Island"];
    static readonly int Ingots=All.First(o=>o.Zone=="Journey's End").Id;
    // On the way back to Journey's End with the spikes.
    bool Returning=>Current.Id==Ingots+1 && P.Bag.Contains("ingots") && !P.Bag.Contains("spikes");
    // Ngakanu before the story goes there: only to trade the Shark Fin.
    bool Trading(string key)=>key=="ngakanu" && P.Visited.Contains(At("Whakapanu Island")) && !P.Visited.Contains(At("Arastas")) && !P.Visited.Contains(At("The Excavation"));
    // Straight from the Singing Caverns, while the fin is still in the bag.
    public bool Fin=>Mode>0 && Current.Zone=="Singing Caverns" && Norm(Zone)=="singingcaverns" && !P.Bag.Contains("fin") && !P.Visited.Contains(At("Ngakanu"));
    // Areas where the story step leads out, so the bonus area beside it comes first.
    bool Beside=>Current.Zone is "Fallen Estates" or "The Drowned City";
    public Objective? First=>!Away && Beside && Ahead() is {} side && Optional(side) && side.Stop>Current.Stop && !P.Visited.Contains(side.Stop)?side:null;
    // A bonus area right before this one that was walked past.
    public Objective? Forgot()
    {
        if(Away || Current.Stop==Gate || Catching || !P.Visited.Contains(Current.Stop))return null;
        Objective? missed=null;
        foreach(var stop in Route().Where(o=>o.Act==Current.Act && o.Stop<Current.Stop).GroupBy(o=>o.Stop).Reverse()){
            var o=stop.First();
            if(P.Visited.Contains(o.Stop))return missed;
            if(!Optional(o) || Islands.Any(t=>In(t,o.Stop)) || stop.All(x=>P.Done.Contains(x.Id)))return null;
            missed=o;
        }
        return null;
    }
    public bool Behind(Objective o)=>o.Stop<Current.Stop && !P.Visited.Contains(o.Stop);
    public string Leave(Objective o)
    {
        int at=Array.FindIndex(Islands,t=>t.First==o.Zone);
        if(at<0 && Behind(o)){
            return "Go to "+Near(o);
        }
        // Speedrun skips the bonus islands.
        var isles=Islands.Where(t=>Route().Any(x=>x.Stop==At(t.First) || x.Stop==At(t.Last))).ToArray();
        return at<0?"Go to "+Exit(o):$"Go to {o.Zone} (island {isles.Count(t=>t.First!=o.Zone && Finished(t))+1} of {isles.Length})";
    }
    public string Near(Objective o)=>Regex.Replace((All.LastOrDefault(x=>x.Stop<o.Stop && x.Act==o.Act && Plain(o.How).Contains(Plain(x.Zone))) is {} near?near.Zone+" → ":"")+o.Zone,@"\bThe ","");
    // The guide in Kingsmarch between the islands, and in Ngakanu with the fin: what to hand in, then where to sail.
    public List<(string Text,string Bonus)>? Errands()
    {
        string key=Norm(Zone);bool trade=Trading(key);
        bool open=Current.Stop>=At("Kedge Bay") && Current.Stop<=At("Plunder's Point");
        if(!trade && !(key=="kingsmarch" && open))return null;
        List<(string,string)> rows=[];
        var next=open && (Norm(Current.Zone)==key || !Away && !trade || trade && P.Visited.Contains(Current.Stop))?Ahead():Current;
        if(trade){
            rows.Add(("Give the Shark Fin to Kaimana in the great hall",""));
            rows.Add(("Choose a lesson → right-click it",All.First(o=>o.Zone=="Whakapanu Island").Bonus));
        }else{
            int carry=Pieces.Count(z=>P.Bag.Contains(z));
            string piece=carry==0?"":carry==1?"Give the map piece to Dannig at the forge":$"Give the {carry} map pieces to Dannig at the forge";
            if(Current.Id==Ingots && !Away){
                rows.Add((Here(Current.Lines[1]),""));if(piece!="")rows.Add((piece,""));rows.Add((Current.Lines[2],""));return rows;
            }
            if(!Away)rows.Add((Here(Current.Lines[^1]),Current.Bonus));
            if(next?.Zone=="Plunder's Point"){
                rows.Add(("Give Dannig all 4 map pieces at the forge",""));
                if(rows.Count<2)rows.Add(("Missing one? Its icon on the sailing map is not crossed out",""));
            }else{
                if(piece!="")rows.Add((piece,""));
                if(P.Bag.Contains("Whakapanu Island") && P.Visited.Contains(At("Singing Caverns")) && !P.Bag.Contains("fin") && Mode>0 && rows.Count<2)
                    rows.Add(("Shark Fin: go to Ngakanu → Kaimana",All.First(o=>o.Zone=="Whakapanu Island").Bonus));
            }
        }
        if(rows.Count==0)rows.Add(("Talk to Makoru on the jetty",""));
        if(next!=null)rows.Add((Islands.FirstOrDefault(t=>In(t,next.Stop)).First is {} isle && isle!=next.Zone?$"Go to {isle} → {next.Zone}":Leave(next),Reward(next)));
        if(rows.Count==2 && next!=null && !trade)rows.Add((next.Lines[0],""));
        return rows;
    }
    // Keeps track of what was picked up on the islands and whether town has had its chance to take it.
    void Carry(string key)
    {
        if(key=="kingsmarch"){P.Bag.Add("town");return;}
        if(Town(key) || !All.Any(o=>Norm(o.Zone)==key))return;
        if(P.Bag.Remove("town"))foreach(string z in Pieces)P.Bag.Remove(z);
        if(Pieces.FirstOrDefault(z=>Norm(z)==key) is {} got)P.Bag.Add(got);
    }
    // Back in town between those trips: send them to one that is still open, or on when all are finished.
    bool Between(Objective here,int[] visits)
    {
        var set=Trips.FirstOrDefault(s=>All.First(o=>o.Zone==s[0].First).Act==here.Act);
        if(set==null)return false;
        int first=At(set[0].First),end=visits.FirstOrDefault(v=>v>At(set[^1].Last),-1);
        if(end<0 || here.Stop<=visits.Last(v=>v<first) || here.Stop>end)return false;
        if(set.All(Finished)){
            P.Visited.Add(end);P.Furthest=Math.Max(P.Furthest,end);
            if(here.Stop!=end)Jump((Route().FirstOrDefault(o=>o.Stop==end && !P.Done.Contains(o.Id))??Route().First(o=>o.Stop>=end)).Id);
            return true;
        }
        if(set.Any(t=>In(t,here.Stop) && !Finished(t)))return true;
        if(here.Stop<first)return false;
        var open=set.First(t=>!Finished(t));
        Jump(Route().First(o=>In(open,o.Stop)).Id);
        return true;
    }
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
    // Areas the story does not need. They are in the route for their rewards, and nothing waits for them.
    static readonly HashSet<string> Side=["Mud Burrow","Freythorn","Trial of the Sekhemas","Venom Crypts","Temple of Chaos","The Azak Bog","The Molten Vault",
        "Kedge Bay","Journey's End","Isle of Kin","Volcanic Warrens","Plunder's Point","Eye of Hinekora","Halls of the Dead","Trial of the Ancestors","The Grand Arena","Blighted Crypt","Den of Pleasure"];
    public static bool Optional(Objective o)=>Side.Contains(o.Zone);
    public string Go(Objective o,bool way=false)=>"Go to "+(way?Exit(o):Place(o));
    public string Exit(Objective o)
    {
        // From elsewhere: first the area it is in, then the area itself.
        var m=Regex.Match(Road(o),"^go to (?:the )?(.+?)(?: → .*)?$");
        return m.Success && m.Groups[1].Value!="town"?m.Groups[1].Value+" → "+Place(o):Place(o)+Way(o);
    }
    // How to get into an area, for example a door to look for.
    public string How(Objective o)=>Place(o)==o.Zone?o.How:"";
    string Way(Objective o)
    {
        string how=Road(o);
        return how==""?"":": "+how;
    }
    // Where the way in starts: nothing when the player is already there, otherwise an area to go to first.
    public string Road(Objective o)
    {
        string how=How(o);var m=Regex.Match(how,"^(?:in|on) (.+?)(?: → (.*))?$");
        if(!m.Success || !All.Any(x=>Norm(x.Zone)==Norm(m.Groups[1].Value)))return how;
        if(Norm(m.Groups[1].Value)==Norm(Zone==""?Current.Zone:Zone))return m.Groups[2].Value;
        return "go to "+how[3..];
    }
    // A step without "go to" the place where the player already is.
    public string Here(string text)
    {
        var m=Regex.Match(text,"^[Gg]o to (?:the )?(.+?) → (.)");
        if(!m.Success || Zone=="" || !(m.Groups[1].Value=="town"?Town(Norm(Zone)):Norm(m.Groups[1].Value)==Norm(Zone)))return text;
        return char.ToUpperInvariant(m.Groups[2].Value[0])+text[m.Length..];
    }
    // The story area after a side area.
    public Objective? Beyond=>Route().FirstOrDefault(x=>x.Stop>Current.Stop && !Optional(x));
    // The area after this one.
    public Objective? Ahead()
    {
        if(Current.Stop==Gate || Catching)return Missed(Current.Stop)??(Catching?Resume():Later());
        return Later();
    }
    Objective? Later()=>Skipped()??Route().FirstOrDefault(x=>x.Stop>Current.Stop && !P.Done.Contains(x.Id) && !Past(x) && !(Beside && Optional(x) && P.Visited.Contains(x.Stop)));
    // The last stop of each act where it is easy to go back. Bonus areas that were never entered come first there.
    public static readonly int[] Gates=[20,43,61,79,100];
    int Gate=>Current.Act<=Gates.Length?Gates[Current.Act-1]:-1;
    // Back from the last stop to pick up what was missed.
    bool Catching=>P.Furthest==Gate && Current.Stop<Gate;
    Objective? Resume()=>Route().FirstOrDefault(o=>o.Stop>=Gate+(Town(Norm(All.First(x=>x.Stop==Gate).Zone))?0:1) && !P.Done.Contains(o.Id));
    // Only areas that were passed while the guide was watching, so a late start does not send anybody back.
    Objective? Missed(int except=-1)
    {
        Objective? before=null;
        foreach(var stop in Route().Where(o=>o.Act==Current.Act && o.Stop<Gate).GroupBy(o=>o.Stop)){
            var first=stop.First();
            if(before!=null && P.Visited.Contains(before.Stop) && !P.Visited.Contains(first.Stop) && first.Stop!=except &&
                (Optional(first) || stop.Any(o=>o.Bonus!="")) && stop.Any(o=>!P.Done.Contains(o.Id)))return stop.First(o=>!P.Done.Contains(o.Id));
            before=first;
        }
        return null;
    }
    // The first reward in an area says why to go there.
    public string Reward(Objective o)=>Route().FirstOrDefault(x=>x.Stop==o.Stop && x.Bonus!="" && !P.Done.Contains(x.Id)) is {} reward?Gain(reward):"";
    public string Place(Objective o)
    {
        var (zones,_,name)=Groups.FirstOrDefault(g=>g.Zones.Contains(o.Zone));
        return zones!=null && Route().Where(x=>zones.Contains(x.Zone)).All(x=>!P.Visited.Contains(x.Stop) && !P.Done.Contains(x.Id))?name:o.Zone;
    }
    public Objective? Upcoming()
    {
        var next=Open(P.Cursor);
        return next?.Stop==Current.Stop?next:Ahead();
    }
    // In town, the part of a step that was done in its area is left out.
    public int FirstLine(Objective o)=>o==Current && Handin(o) && Zone!="" && Norm(Zone)!=Norm(o.Zone)?Math.Max(0,Array.FindIndex(o.Lines,Given)):0;
    // What is left in this area after the current step.
    public IEnumerable<Objective> Rest()=>Route().Where(x=>x.Stop==Current.Stop && x.Id>Current.Id && !P.Done.Contains(x.Id));
    // What the guide draws: the current step and the rest, without steps that the one above already says.
    public List<Objective> Shown()
    {
        // Two trips to town, one at a time.
        if(Current.Id==Ingots)return [Current];
        List<Objective> list=[Current];bool said=!Current.Folded;
        foreach(var o in Rest())if(!o.Folded || !said){list.Add(o);said=!o.Folded;}
        return list;
    }
    // The reward of a step and of the steps it already says.
    public string Gain(Objective o)
    {
        var all=o.Folded?[o.Bonus]:All.Skip(o.Id+1).TakeWhile(x=>x.Stop==o.Stop && x.Folded).Select(x=>x.Bonus).Prepend(o.Bonus).Where(x=>x!="").ToArray();
        return all.Length==0?"":all.Length==1?all[0]:$"{all.Length} bonuses";
    }
    // A long list that ends in town leaves out the next area until the player is in town.
    public bool Leaving(int rows)=>Current.Id!=Ingots && (rows<3 || !Handin(Shown()[^1]) || Zone!="" && Town(Norm(Zone)));
    public string Next(bool way=false)
    {
        var n=Upcoming();
        return n==null?"Review your bonuses in F5":n.Stop==Current.Stop?n.Action:Go(n,way);
    }
    static string Plain(string s)=>Regex.Replace(s.Trim().ToLowerInvariant().Replace("’","'"),@"^the |[^a-z0-9]","");
    // Two areas are part of a stop with another name.
    public static string Norm(string s)=>Plain(s) switch{"dreadnoughtvanguard"=>"dreadnought","roothollow"=>"grimtangle","trialofchaos"=>"templeofchaos","dreadnoughtswake"=>"dreadnought",var key=>key};
    static bool Town(string key)=>key is "clearfellencampment" or "arduracaravan" or "zigguratencampment" or "kingsmarch" or "hideaway" or "allthatremains" or "corruptedexpanse";
    // Steps that start in an area and end with somebody in town.
    public static bool Handin(Objective o)=>!Town(Norm(o.Zone)) && Given(o.Action);
    static bool Given(string s)=>Regex.IsMatch(s,"[Gg]o to (town|Ziggurat Refuge)");
    public void Enter(string zone)
    {
        if(Move(zone) && Current.Stop==Gate && Town(Norm(Current.Zone)) && !P.Done.Contains(Current.Id) && Missed() is {} missed)Jump(missed.Id);
    }
    // True when the area changed.
    bool Move(string zone)
    {
        bool left=Town(Norm(Zone));
        string key=Norm(zone);
        if(key.Length==0 || key is "unknown" or "null" or "atlas" or "worldmap")return false;
        if(Plain(zone)==Plain(Zone))return false;
        Zone=zone;Hint="";Revision++;
        var found=Route().Where(o=>Norm(o.Zone)==key).ToArray();
        // Keep the guide up in campaign areas that the chosen route skips.
        Paused=!All.Any(o=>Norm(o.Zone)==key) && key!="zigguratrefuge";
        // The camp in the past and after the Beast has no stop of its own.
        if(key=="zigguratrefuge" && Route().FirstOrDefault(o=>Handin(o) && o.Act==6 && !P.Done.Contains(o.Id)) is {} book && Current.Stop==book.Stop)Jump(book.Id);
        if(found.Length==0)return true;
        Carry(key);
        if(Trading(key)){P.Bag.Add("fin");return true;}
        // Back from a visit to an older act: go on where the player was.
        if(Town(key) && found[0].Act>Current.Act && P.Furthest>=0 && All.First(o=>o.Stop==P.Furthest).Act==found[0].Act)
            P.Cursor=(Route().FirstOrDefault(o=>o.Stop==P.Furthest && !P.Done.Contains(o.Id))??Route().Last(o=>o.Stop<=P.Furthest)).Id;
        var here=Current;
        if(here.Id==Ingots && key=="kingsmarch" && P.Visited.Contains(here.Stop))P.Bag.Add("ingots");
        // Back from town with the spikes.
        if(here.Stop==All[Ingots].Stop && P.Bag.Contains("ingots") && !P.Bag.Contains("spikes") && (key is "kedgebay" or "journeysend")){
            P.Done.Add(Ingots);if(key=="journeysend")P.Bag.Add("spikes");
            if(!P.Done.Contains(Ingots+1)){Jump(Ingots+1);return true;}
        }
        // Out of the latest area with something to hand in: say who gets it, without waiting for a tick.
        int from=Catching?here.Stop:P.Furthest;
        var hand=Handin(here) && here.Stop==from && !P.Done.Contains(here.Id)?here:Route().FirstOrDefault(o=>o.Stop==from && Handin(o) && !P.Done.Contains(o.Id));
        if(hand!=null && here.Stop<=hand.Stop && P.Visited.Contains(hand.Stop)){
            if(key==Norm(hand.Zone)){Jump(Route().First(o=>o.Stop==hand.Stop && !P.Done.Contains(o.Id)).Id);return true;}
            if(found.Any(o=>o.Stop<hand.Stop)){
                // Back from town, so the item has had its chance. Go on.
                Jump((here==hand && left && !Town(key) && hand.Mode>0?Ahead()??hand:hand).Id);return true;
            }
        }
        // Back outside after one of several areas that can be done in any order. Send them to the next one.
        if(Groups.Any(g=>g.Zones.Contains(here.Zone) && Norm(g.Outside)==key) && Skipped() is {} other){Jump(other.Id);return true;}
        if(P.Furthest==Gate && here.Stop<=Gate && Norm(here.Zone)!=key && found.All(o=>P.Visited.Contains(o.Stop) || o.Stop>P.Furthest) && found.Any(o=>o.Stop<=P.Furthest)){
            // On the way to a missed area, or back in town from it.
            if(Missed() is {} target && (Town(key) || Plain(target.How).Contains(key))){Jump(target.Id);return true;}
            if(Catching && Town(key) && Resume() is {} on){Jump(on.Id);return true;}
        }
        // Prefer the next occurrence on revisits, but never skip an entire leg on a town portal.
        bool hub=Town(key);
        var visits=found.Select(o=>o.Stop).Distinct().ToArray();
        int stop=visits.Contains(here.Stop)?here.Stop:visits.FirstOrDefault(v=>v>P.Furthest,visits.Last());
        if(hub && found[0].Act==here.Act && Between(here,visits))return true;
        // The stop right after this one counts even if an earlier town trip already reached it.
        int after=Route().FirstOrDefault(x=>x.Stop>here.Stop)?.Stop??-1;
        // In town before a side area that comes first: that area is next.
        int main=Route().FirstOrDefault(x=>x.Stop>here.Stop && !Optional(x))?.Stop??-1;
        if(hub && P.Visited.Contains(here.Stop) && Route().FirstOrDefault(x=>x.Stop==after) is {} side && Optional(side) && visits.Contains(main)){
            if(!P.Visited.Contains(after)){Jump(side.Id);return true;}
            after=main;
        }
        if(P.Furthest>=0 && visits.Contains(after) && !visits.Contains(here.Stop))stop=after;
        else if(P.Furthest>=0 && (hub || visits.Length>1) && !visits.Contains(here.Stop)){
            int next=Route().FirstOrDefault(x=>x.Stop>Math.Max(here.Stop,P.Furthest))?.Stop??-1;
            if(hub && stop!=next && here.Act==found[0].Act){
                // Done with a side area, so go to the next one.
                if(Optional(here) && P.Visited.Contains(here.Stop) && Open(Route().Last(o=>o.Stop==here.Stop).Id) is {} more)Jump(more.Id);
                return true;
            }
            if(stop!=next && visits.Any(v=>v<=P.Furthest))stop=visits.Last(v=>v<=P.Furthest);
        }
        P.Visited.Add(stop);P.Furthest=Math.Max(P.Furthest,stop);
        if(here.Stop==stop && !P.Done.Contains(here.Id))return true;
        var tasks=found.Where(x=>x.Stop==stop).ToArray();
        // Back in an area with every step ticked: a tick can be a mistake, so show its last step again. Passive points are certain.
        var open=tasks.FirstOrDefault(x=>!P.Done.Contains(x.Id))??tasks.LastOrDefault(x=>x.Bonus!="+2 passive pts");
        Jump((open??Route().FirstOrDefault(o=>o.Stop>stop && !P.Done.Contains(o.Id))??tasks.Last()).Id);
        return true;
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
