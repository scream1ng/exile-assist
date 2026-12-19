using ExileAssist;
using SkiaSharp;
using System.Diagnostics;

int checks=0;
void Check(bool ok,string name)
{
    if(!ok) throw new Exception($"FAILED: {name}");
    checks++;
}
void Group(string name,Action action)
{
    int before=checks;
    action();
    Console.WriteLine($"PASS {name} ({checks-before} checks)");
}
var output=Path.GetFullPath(args.FirstOrDefault() ?? "rendered");
Directory.CreateDirectory(output);
static void Icon(string path)
{
    int[] dims=[16,24,32,48,64,128,256];
    List<byte[]> entries=[];
    foreach(int n in dims)
    {
        using var image=Renderer.AppMark(n);
        using var png=image.Encode(SKEncodedImageFormat.Png,100);
        entries.Add(png.ToArray());
    }
    using var w=new BinaryWriter(File.Create(path));
    w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)dims.Length);
    int offset=6+16*dims.Length;
    for(int i=0;i<dims.Length;i++)
    {
        w.Write((byte)dims[i]);w.Write((byte)dims[i]);w.Write((ushort)0);
        w.Write((ushort)1);w.Write((ushort)32);
        w.Write(entries[i].Length);w.Write(offset);
        offset+=entries[i].Length;
    }
    foreach(byte[] item in entries) w.Write(item);
}
if(args.Length==2 && !args[1].StartsWith("--"))Icon(args[1]);

Target game=new(25,-1920,0,1920,1080);
Group("Foreground, release, dismissal and stale results",()=>{
    Session s=new();
    Check(!s.Press(Session.F9,0),"no scan outside game");
    Check(!s.Press(Session.Escape,0),"unused Esc");
    Check(Session.GameTitle("Path of Exile 2"),"recognise title");
    Check(!Session.GameTitle("Path of Exile 2 - Chrome"),"do not hijack browser");
    Check(!Session.GameTitle(null),"no foreground");
    s.Focus(game,1);
    Check(!s.Press('D',5),"D unbound");
    Check(s.Press(Session.F9,10) && s.Visible,"show");
    Check(s.Press(Session.F9,20) && s.Visible,"replace on repeat");
    s.Focus(game,12010);Check(s.Visible,"repeat restarts lifetime");
    s.Focus(game,12020);Check(!s.Visible,"timeout");
    s.Press(Session.F9,12040);Check(s.Press(Session.Escape,12060) && !s.Visible,"Esc");
    foreach(Target? next in new Target?[]{null,game with{Top=42},game with{Left=5},game with{Window=42},game with{Width=1600},game with{Height=450}})
    {
        s.Focus(game,14000);s.Press(Session.F9,14001);s.Focus(next,14002);
        Check(!s.Visible,"invalidate stale state");
    }
    s.Focus(game with{Width=0},14040);Check(s.Foreground==null,"minimised");
    s.Focus(game with{Width=99999},14042);Check(s.Foreground==null,"absurd dimensions");
    s.Focus(game,15000);s.Press(Session.F9,15001);
    s.Configure(0x76);
    Check(!s.Visible && !s.Press(Session.F9,15002),"old key removed");
    Check(s.Press(0x76,15003),"rebind");
    s.Dismiss();Check(!s.Visible,"dismissal");
});
Group("Simulated registration conflict and rebind",()=>{
    var calls=new List<int>();
    Binding binding=new(k=>{calls.Add(k);return k!=Session.F9;},()=>calls.Add(-1));
    binding.Want(Session.F9);
    Check(binding.Failed,"reported contention");
    binding.Want(Session.F9);Check(calls.Count==1,"no retry loop");
    binding.Want(0x79);Check(!binding.Failed && binding.Active==0x79,"rebind");
    binding.Want(0);binding.Want(0);
    Check(calls.SequenceEqual([Session.F9,0x79,-1]),"unregister once");
});

var at=DateTimeOffset.UtcNow;
var folder=Path.Combine(output,Guid.NewGuid().ToString("N"));
using var seed=new Market(folder,Feeds.DefaultLeague);
var book=seed.Snapshot;
Quote QuoteFor(string s)=>book.Names[Book.Clean(s)].Single();
Row Line(string s,float y=100,float x=260,float w=148,float h=16,float confidence=96)=>new([new Word(s,new(x,y,w,h),confidence)]);
List<Hit> Read(params Row[] rows)=>Recognition.FromRows(book,[..rows],1);
var english=QuoteFor("Greater Resolve Rune");
var known=english with{At=at,Chaos=.1234m};
Group("Runeshape rewards below recipe symbols",()=>{
    foreach(int scale in new[]{1,2}){
        int w=800*scale,h=940*scale;
        var frame=new Frame(w,h,new byte[w*h*4]);
        foreach(var (top,height) in new[]{(140,98),(248,98),(356,52),(419,52)})
            for(int y=top*scale;y<(top+height)*scale;y++)
                for(int x=44*scale;x<700*scale;x++){
                    int k=(y*w+x)*4;
                    frame.Pixels[k]=145;frame.Pixels[k+1]=173;frame.Pixels[k+2]=190;frame.Pixels[k+3]=255;
                }
        var bands=Rewards.Bands(frame).ToList();
        foreach(int y in new[]{215,323,382,445})
            Check(bands.Any(b=>Math.Abs(b.MidY/scale-y)<2 && b.H/scale<55),"reward strip "+y);
    }
    using var ui=new Renderer();
    var orb=QuoteFor("Orb of Annulment") with{At=at,Chaos=5.22m,DivineRate=20m};
    var rewards=new Result(1066,955,book.League,[
        new Hit(new(456,201,242,26),SourceKind.Reward,orb.Name,orb,2),
        new Hit(new(460,309,238,26),SourceKind.Reward,orb.Name,orb,1)]);
    var labels=ui.Arrange(rewards,at).OrderBy(b=>b.Bounds.Y).ToArray();
    Check(labels.Length==2 && labels[0].Amount==10.44m && labels[0].Label=="2× → 10.4" && labels[1].Label=="5.22","independent stack totals");
    Check(!labels[0].Bounds.Overlaps(labels[1].Bounds),"separate badges");
});
Group("Round-trip every unambiguous exchange name and Runeshape stack size",()=>{
    foreach(var group in book.Names.Values.Where(g=>g.Length==1 && !g[0].Stash)){
        var q=group[0];
        foreach(int qty in new[]{1,2,3,4,6,10}){
            var hit=Rewards.ParseReward($"{qty}× {q.Name.Replace('\'','’')}",book);
            Check(hit.item==q && hit.quantity==qty,"reward "+q.Id+" "+qty);
        }
    }
    foreach(string label in new[]{"Rare Unique Item","1x Verisium Pile","Support: Concussive Runes",
            "Skill Level 20: Repulsion","5x Random Currency","1x Uncut Skill Gem (Level ?)"}){
        Check(Rewards.ParseReward(label,book).item==null,"skip ambiguous "+label);
    }
});
Group("Runeshape quantity OCR and exact uncut gem levels",()=>{
    foreach(var prefix in new[]{"1x","ix","Ix","lx","i ×","iX"}){
        var hit=Rewards.ParseReward(prefix+" Uncut Skill Gem (Level 19)",book);
        Check(hit.item?.Id=="uncut-skill-gem-19" && hit.quantity==1,"level 19 "+prefix);
    }
    foreach(var prefix in new[]{"111x","II1x","|ix","11ix","six","0x","1ix"})
        Check(Rewards.ParseReward(prefix+" Uncut Skill Gem (Level 19)",book).item==null,"reject "+prefix);
    Check(Rewards.ParseReward("ix Uncut Skill Gem",book).item==null,"missing level");
    Check(Rewards.ParseReward("ix Uncut Skill Gem (Level 29)",book).item==null,"unknown level");
    Check(Rewards.ParseReward("ix Uncut Spirit Gem (Level 19)",book).item?.Id=="uncut-spirit-gem-19","spirit");
    Check(Rewards.ParseReward("2x Uncut Support Gem (Level 5)",book).quantity==2,"support stack");
});
Group("Uncut gem prices by level and type",()=>{
    var gems=new[]{"Skill","Spirit","Support"}.Select((type,i)=>{
        var gem=QuoteFor($"Uncut {type} Gem (Level 5)") with{At=at,Chaos=1.5m+i};
        return new Hit(new(102+174*i,295,168,22),SourceKind.GemHeader,gem.Name,gem,1);
    }).ToList();
    using var ui=new Renderer();
    var scan=new Result(2048,1157,book.League,gems);
    foreach(var mode in Enum.GetValues<CurrencyMode>()){
        ui.Mode=mode;
        foreach(bool totals in new[]{true,false}){
            ui.StackTotals=totals;
            var labels=ui.Arrange(scan,at);
            Check(labels.Count==3 && labels.All(b=>b.Bounds==b.Hit.Box),"one badge per type in header");
            Check(labels.Select(b=>b.Amount).SequenceEqual(new decimal?[]{1.5m,2.5m,3.5m}),"unit prices independent of stack setting");
            using var overlay=ui.Live(scan,null,at);
            Check(overlay.GetPixel(105,302).Alpha>0 && overlay.GetPixel(105,333).Alpha==0,"preserve level numerals");
        }
    }
});
Group("Stable release checks",()=>{
    var v=new Version(0,6,0);
    string address="https://github.com/"+ReleaseAsset.Repo+"/releases/download/v0.7.0/";
    string file="Exile-Assist-0.7.0-Windows-x64.zip";
    byte[] data=[1,2,3];
    string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
    var json=System.Text.Json.JsonSerializer.Serialize(new{tag_name="v0.7.0",draft=false,prerelease=false,assets=new[]{new{name=file,browser_download_url=address+file,digest="sha256:"+hash,size=3}}});
    var release=ReleaseAsset.Read(json,v)!;
    Check(release.Version==new Version(0,7,0),"upgrade");
    Check(ReleaseAsset.Read(json,release.Version)==null && ReleaseAsset.Read(json,new Version(1,0,0))==null,"no downgrade");
    Check(ReleaseAsset.Read(json.Replace("false","true"),v)==null,"skip preview");
    release.Verify(new MemoryStream(data));
    bool Reject(Action test){try{test();return false;}catch(InvalidDataException){return true;}}
    Check(Reject(()=>release.Verify(new MemoryStream([1,2,4]))),"reject altered file");
    Check(Reject(()=>ReleaseAsset.Read(json.Replace("github.com","example.org"),v)),"reject wrong host");
    Check(Reject(()=>ReleaseAsset.Read(json.Replace(hash,""),v)),"require digest");
});
Group("Auto unit thresholds, saved rates and unrounded stack values",()=>{
    var sample=known with{DivineRate=20m,ExaltedRate=.05m};
    Check(Renderer.FormatPrice(.05m,sample)==("exalted","1"),"one ex");
    Check(Renderer.FormatPrice(.35m,sample)==("exalted","7"),"small values");
    Check(Renderer.FormatPrice(1m,sample)==("chaos","1"),"chaos boundary");
    Check(Renderer.FormatPrice(19.1m,sample)==("chaos","19.1"),"below divine");
    Check(Renderer.FormatPrice(20m,sample)==("divine","1"),"divine boundary");
    Check(Renderer.FormatPrice(31m,sample)==("divine","1.55"),"fractional divine");
    Check(Renderer.FormatPrice(.8m,sample,false)==("chaos","0.8"),"manual mode");
    Check(Renderer.FormatPrice(.8m,sample with{ExaltedRate=null})==("chaos","0.8"),"missing rate");
    Check(Renderer.FormatPrice(.00001m,sample)==("exalted","<0.01"),"smallest amount");
    Check(Renderer.FormatPrice(english.Chaos!.Value,english).unit=="exalted","seed rate");
    using var ui=new Renderer();
    var result=new Result(1920,1080,"test",[new Hit(new(220,200,54,54),SourceKind.Cell,"sample",sample,200)]);
    Check(ui.Mode==CurrencyMode.Auto && ui.Arrange(result,at).Single().Unit=="divine","default auto");
    Check(Renderer.ConvertPrice(1m,sample,CurrencyMode.Exalted)==("exalted","20"),"force ex above chaos");
    Check(Renderer.ConvertPrice(20m,sample,CurrencyMode.Exalted)==("exalted","400"),"force ex above divine");
    Check(Renderer.ConvertPrice(10m,sample,CurrencyMode.Divine)==("divine","0.5"),"fixed divine");
    Check(Renderer.ConvertPrice(.7m,sample,CurrencyMode.Chaos)==("chaos","0.7"),"fixed chaos");
    Check(Renderer.ConvertPrice(1m,sample with{ExaltedRate=null},CurrencyMode.Exalted).label=="—","missing rate");
    foreach(var next in new[]{CurrencyMode.Exalted,CurrencyMode.Chaos,CurrencyMode.Divine,CurrencyMode.Auto})
    {
        ui.Cycle();Check(ui.Mode==next,"F6 currency rotation");
    }
    var reward=new Result(1000,700,"test",[new Hit(new(350,185,300,30),SourceKind.Reward,"sample",sample with{Chaos=.135m},3)]);
    ui.StackTotals=false;
    Check(ui.Arrange(reward,at).Single().Label=="3× → 8.1","reward stack total regardless of inventory setting");
    ui.StackTotals=true;
    ui.Mode=CurrencyMode.Auto;
    Check(ui.Arrange(result,at).Single().Unit=="divine","stack first");
    ui.StackTotals=false;
    Check(ui.Arrange(result,at).Single().Unit=="exalted","each");
});
Group("Runeshape ranking, prices, filters and calibration",()=>{
    using var ui=new Renderer();
    var q=known with{Chaos=.3m,ExaltedRate=.2m,DivineRate=30m};
    Hit RowHit(int y,decimal price,int? qty=1)=>new(new(240,y,320,30),SourceKind.Reward,"test",q with{Chaos=price},qty);
    var a=RowHit(100,.4m,3);
    var b=RowHit(165,1.1m);
    var c=RowHit(230,9999m,null);
    var old=RowHit(295,100m) with{Quote=q with{Chaos=100m,At=at.AddDays(-2)}};
    var other=RowHit(360,90m) with{Source=SourceKind.Title};
    var scan=new Result(960,640,book.League,[a,b,c,old,other]);
    foreach(var mode in Enum.GetValues<CurrencyMode>()){
        ui.Mode=mode;
        var badges=ui.Arrange(scan,at);
        Check(badges.Single(v=>v.Best).Hit==a,"compare raw stacks in "+mode);
        Check(badges.Where(v=>v.Hit.Source==SourceKind.Reward).Select(v=>v.Bounds.H).Distinct().Count()==1,"uniform row scale");
    }
    var tied=scan with{Hits=[a,b with{Quote=q with{Chaos=1.2m}}]};
    Check(ui.Arrange(tied,at).Count(v=>v.Best)==2,"exact ties");
    Check(!ui.Arrange(scan with{Hits=[a,old]},at).Any(v=>v.Best),"no contest");
    ui.Choose(13);
    Check(!ui.Arrange(scan,at).Any(v=>v.Best),"disable highlight");
    ui.Choose(10);ui.Choose(12,true);
    Check(ui.Multiple==11 && !ui.Passes(a,at),"custom Exalted minimum");
    ui.Choose(11,true);ui.Choose(10);
    ui.StackTotals=false;
    Check(ui.Passes(a,at) && !ui.Passes(RowHit(1,.99m),at) && ui.Passes(RowHit(2,1),at),"stack minimum includes equality");
    ui.Choose(10);
    Check(!ui.Passes(a,at)&&ui.Passes(old,at)&&ui.Passes(a with{Quote=null},at),"preserve unknowns");
    ui.Choose(9);ui.Choose(15);
    using var copy=new Renderer();
    copy.Restore(ui.Preferences());
    Check(copy.Minimum==3 && !copy.Highlight && copy.Calibration==Contrast.Dim,"persist choices");
    copy.Restore(["999","0","bad","4"]);
    Check(copy.Minimum==3 && copy.Multiple==1 && copy.Calibration==Contrast.Dim,"invalid settings");
    for(int i=0;i<3;i++){
        var r=Renderer.Profiles[i];Check(Renderer.MenuHit(r.X+3,r.MidY,true)==14+i,"profile target");
    }
    Check(Renderer.MenuHit(230,265,true)==-1,"hidden controls disabled");
    Check(Rewards.ParseReward("1x Warding Rune ofthe Unknown",book).item==null,"unknown stays unknown");
    Check(Rewards.ParseReward("1x UncutSkill Gem (Level 19)",book).item?.Id=="uncut-skill-gem-19","merged words");
    Check(Rewards.ParseReward("1x UncutSkill Gem (Level 29)",book).item==null,"merged words preserve tier");
    Check(Rewards.ParseReward("1x AB CD",new Book("test",[new Quote("Currency","a","ABC D","","","",false,1,at),new Quote("Currency","b","A BCD","","","",false,1,at)])).item==null,"do not guess ambiguous spacing");
});
Group("Catalogue and exact conversions",()=>{
    Check(book.Count==24 && book.Items.Length>1000,"full seed");
    Check(Feeds.All.Distinct().Count()==Feeds.All.Length,"no duplicate feeds");
    Check(book.League==Feeds.DefaultLeague && !book.Items.Any(x=>x.Title.Length==0),"league and identities");
    foreach(var feed in Feeds.All)Check(book.Items.Any(q=>q.Feed==feed && q.Chaos>0),"quotes for "+feed);
    Check(QuoteFor("Chaos Orb").Chaos==1,"chaos base");
    Check(book.Images[QuoteFor("Exalted Orb").Art].Length>=3,"tier ambiguity");
    Check(english.Chaos==.006631m*19.73m && Book.Amount(english.Chaos)=="0.13","seed rune rate");
    Check(Book.Amount(0)=="—" && Book.Amount(null)=="—" && Book.Amount(.0009m)=="<0.01","tiny or missing amounts");
    Check(!Book.Usable(known,at.AddDays(2)) && Book.Age(known,at.AddHours(3.5))=="3h","stale policy");
    const string data="""
     {"core":{"primary":"divine","rates":{"chaos":19.5}},"items":[{"id":"two","name":"Second"},{"id":"one","name":"First"},{"id":"no","name":"Unavailable"}],"lines":[{"id":"one","primaryValue":3},{"id":"two","primaryValue":0.2}]}
     """;
    var feedData=Feeds.Parse("Runes",System.Text.Encoding.UTF8.GetBytes(data),at);
    Check(feedData[0].Chaos==3.90m && feedData[1].Chaos==58.5m && feedData[2].Chaos==null,"ID join and unmatched line");
    bool blocked=false;
    try{Feeds.Parse("Currency","{}"u8.ToArray(),at);}catch(KeyNotFoundException){blocked=true;}
    Check(blocked,"malformed data rejected");
    Check(Feeds.Url(Feeds.DefaultLeague,"Fragments").Contains("Conquerors%20of%20Wraeclast&type=Fragments"),"league escape");
});
Group("OCR word grouping, wraps, ambiguity and totals",()=>{
    var result=Read(Line("Greater Resolve Rune"),Line("Stack Size: 1/10",140));
    Check(result.Count==1 && result[0].Quote==english && result[0].Quantity==1,"rune plus stack");
    Check(Read(Line("Greate R Resolve Rune")).Single().Quote==english,"split word");
    Check(Read(Line("Gre ater"),Line("Resolve Rune",121)).Single().Quote==english,"split tier");
    Check(Read(Line("3 Ancient Crisis Fragments"),Line("2 Greater Essences",142),Line("of Haste",163),
        Line("1x Perfect Exalted Orb",205),Line("10x Simulacrum Splinters",248)).Select(t=>t.Quantity)
        .SequenceEqual(new int?[]{3,2,1,10}),"mixed reward amounts");
    Check(Read(Line("Simulacrum"),Line("Splinter",122)).Single().Name=="Simulacrum Splinter","longest title");
    Check(Read(Line("Simulacrum"),Line("Splinter",180)).Single().Name=="Simulacrum","unrelated line");
    Check(Read(Line("3x Chaos Orb")).Single().Quantity==3,"count before item");
    Check(Read(Line("1× Farrul’s Rune of the Hunt")).Single().Name.Contains("Hunt"),"curly apostrophe");
    Check(Read(Line("Uncut Skill Gem"),Line("Requires: Level 12",136)).Single().Quote==null,"no level guess");
    Check(Read(Line("Uncut Skill Gem"),Line("Level: 12",140)).Single().Name=="Uncut Skill Gem (Level 12)","visible level");
    Check(Read(Line("Greater Resolve Rune"),Line("Stack Size: 410",141)).Single().Quantity==null,"lost slash");
    Check(Recognition.ReadRatio("0/20")==null && Recognition.ReadRatio("20/10")==null && Recognition.ReadRatio("20 / 20")==20,"quantity safety");
    Check(Read(Line("Rare Armor"),Line("Silk Robe",122),Line("Adds 34 Life",144)).Count==0,"skip rare base");
    Check(Read(Line("Temporalis"),Line("Silk Robe",122)).Single().Quote?.Base=="Silk Robe","unique with base");
    Check(Read(Line("Temporalis")).Count==0,"missing base");
    Check(Read(Line("Unknown Rare"),Line("F9"),Line("User Interface"),Line("Roomful of Chaos Orbs")).Count==0,"no substring guess");
    Check(Read(Line("Perfect Chaos Orb",confidence:12)).Count==0,"low confidence");
    var hit=new Hit(new(1,1,1,1),SourceKind.Cell,known.Name,known,20);
    Check(hit.Display(at)=="2.47" && (hit with{Quantity=null}).Display(at)=="0.12 ea","round once for stack");
    Check((hit with{Quote=null}).Display(at)=="?" && (hit with{Quote=known with{Chaos=null}}).Display(at)=="—","uncertainty distinct");
    Check(hit.Display(at.AddHours(25))=="—","expired");
    var scan=new Result(1920,1080,book.League,[hit]);
    var repriced=known with{At=at.AddSeconds(30),Chaos=1.1m};
    Check(scan.Reprice(new Book("Standard",[repriced]))==scan,"late update from another league");
    Check(scan.Reprice(new Book(book.League,[repriced])).Hits[0].Value(at.AddMinutes(1))==22,"late update same identity");
    Check(scan.Reprice(new Book(book.League,[repriced with{Corrupted=true}]))==scan,"no variant crossover");
});
Group("Every word break in the exchange catalogue",()=>{
    var entries=book.Items.Where(x=>!x.Stash && book.Names[x.Title].Length==1).ToArray();
    var subset=new Book(book.League,entries);
    int count=0;
    foreach(var q in entries)
    {
        var words=q.Title.Split(' ');
        for(int i=1;i<words.Length;i++)
        {
            var parts=Recognition.FromRows(subset,[Line(string.Join(' ',words[..i])),Line(string.Join(' ',words[i..]),122)],1);
            Check(parts.Count==1 && parts[0].Quote==q,"two-line name: "+q.Name+" / "+i);
            count++;
        }
    }
    Check(count>1000,"evaluated exchange names");
});
Group("Overlay positions and image matching",()=>{
    using var demo=new Renderer();
    for(int mask=0;mask<8;mask++)
        Check(UpdateView.CanRestart((mask&1)!=0,(mask&2)!=0,(mask&4)!=0)==(mask==0),"defer restart until idle");
    var view=new UpdateView("0.7.0 beta",UpdatePhase.Current,"19:42","0.6.6");
    foreach(var phase in Enum.GetValues<UpdatePhase>()){
        var state=view with{Phase=phase,Detail="0.6.4"};
        Check(state.Busy==(phase==UpdatePhase.Checking || phase==UpdatePhase.Downloading),"busy guard");
        Check((state.Button=="Restart now")==(phase==UpdatePhase.Ready),"restart only if verified");
        Check(state.Running=="0.7.0 beta" && !string.IsNullOrEmpty(state.Status),"running version stays fixed");
        using var frame=demo.Menu(.76f,Feeds.DefaultLeague,"F9",state,7);
        Check(frame.Height<=360 && Renderer.MenuHit(401,371)==7,"compact update button");
    }
    using var panel=demo.Menu(1.5f,Feeds.DefaultLeague,"F9",view);
    using var menuPng=panel.Encode(SKEncodedImageFormat.Png,100);
    File.WriteAllBytes(Path.Combine(output,"settings.png"),menuPng.ToArray());
    for(int i=0;i<Renderer.Controls.Length;i++){var r=Renderer.Controls[i];Check(Renderer.MenuHit(r.X+r.W/2,r.MidY)==i,"menu targets");}
    using var renderer=new Renderer();
    var icons=new IconIndex();
    Check(icons.Count>=600 && icons.Artwork(english.Art)!=null,"art index");
    foreach(var size in new[]{(1280,720),(1920,1080),(2048,1153),(2560,1440),(3440,1440),(3840,2160)})
    {
        int w=size.Item1,h=size.Item2;
        float u=Recognition.Scale(w,h);
        var title=new Hit(new(w*.63f,.32f*h,u*236,18*u),SourceKind.Title,known.Name,known,1);
        var left=title with{Box=new(w-245*u,.45f*h,236*u,18*u)};
        var cells=Enumerable.Range(0,12).Select(i=>new Hit(new(w*.19f+i*u*54,.65f*h,54*u,54*u),SourceKind.Cell,known.Name,known,i+1)).ToList();
        Result scan=new(w,h,book.League,[title,left,..cells]);
        var badges=renderer.Arrange(scan,at);
        Check(badges.Count==14,"one per item");
        Check(badges[0].Bounds.X>=title.Box.Right && badges[1].Bounds.Right<=left.Box.X,"right and screen edge fallback");
        foreach(var b in badges)
        {
            Check(b.Bounds.X>=0 && b.Bounds.Y>=0 && b.Bounds.Right<=w && b.Bounds.Bottom<=h,"bounds");
            Check(!badges.Any(k=>k!=b && b.Bounds.Overlaps(k.Bounds)),"no overlapping tags");
            Check(!title.Box.Overlaps(b.Bounds) && !left.Box.Overlaps(b.Bounds),"title clear");
            if(b.Hit.Source==SourceKind.Cell)Check(b.Bounds.Y>b.Hit.Box.MidY && b.Bounds.Bottom<=b.Hit.Box.Bottom,"cell bottom edge");
        }
        using var bmp=renderer.Live(scan,icons,at);
        Check(bmp.GetPixel(0,0).Alpha==0 && bmp.GetPixel(w/2,h/2).Alpha==0,"transparent field");
        var b0=badges[0].Bounds;
        Check(bmp.GetPixel((int)(b0.X+b0.W/2),(int)b0.MidY).Alpha>200,"badge present");
    }
    Frame blank=new(1280,720,new byte[1280*720*4]);
    Check(icons.Find(blank,book,false).Count==0,"blank image yields no price");
    var token=new CancellationToken(true);
    try{Recognition.Scan(blank,book,null,icons,token);Check(false,"missing cancellation");}catch(OperationCanceledException){Check(true,"cancelled scan");}
});
Group("Tier marks and obstructed corners",()=>{
    var family=book.Images[QuoteFor("Exalted Orb").Art];
    var cell=new Area(50,60,56,56);
    var scene=new Frame(640,360,new byte[640*360*4]);
    Check(IconIndex.ReadTier(scene,cell,family)?.Name=="Exalted Orb","plain variant");
    void mark(int x,int y,int width,int height)
    {
        for(int r=y;r<y+height;r++)Array.Fill(scene.Pixels,(byte)240,(r*scene.W+x)*4,width*4);
    }
    mark(99,101,2,10);
    Check(IconIndex.ReadTier(scene,cell,family)==null,"incomplete numeral");
    mark(94,101,2,10);
    Check(IconIndex.ReadTier(scene,cell,family)?.Name=="Greater Exalted Orb","tier two");
    mark(89,101,2,10);
    Check(IconIndex.ReadTier(scene,cell,family)?.Name=="Perfect Exalted Orb","tier three");
    mark(84,97,20,18);
    Check(IconIndex.ReadTier(scene,cell,family)==null,"obscured numeral");
    Check(IconIndex.ReadTier(scene,cell,[english])==null,"unrelated icon");
});
Group("Offline cache, retries, expiry and league separation",()=>{
    var api=new SimulatedNetwork();
    using var m=new Market(folder,Feeds.DefaultLeague,api);
    var token=CancellationToken.None;
    Task.WhenAll(m.Refresh(token),m.Refresh(token),m.Refresh(token)).GetAwaiter().GetResult();
    Check(api.Hits==25,"one set for three simultaneous checks");
    Check(api.High<=2 && api.High>=1,"concurrency limit");
    Check(m.Snapshot.Count==24 && m.Snapshot.Names[english.Title].Single().Chaos==english.Chaos,"conditional response");
    Check(api.Tags>0,"conditional requests sent");
    var second=new SimulatedNetwork();
    using var again=new Market(folder,Feeds.DefaultLeague,second);
    again.Refresh(token).GetAwaiter().GetResult();
    Check(second.Hits==0 && again.Snapshot.Count==24,"no network for fresh cache");
    var down=new SimulatedNetwork{Fail=true};
    using var aged=new Market(folder+"-aged",Feeds.DefaultLeague,down);
    aged.Refresh(token).GetAwaiter().GetResult();aged.Refresh(token).GetAwaiter().GetResult();
    Check(aged.Snapshot.Count==24 && aged.Snapshot.Names[english.Title].Single().At==english.At && down.Hits==25,"failed network preserves timestamp and throttles retries");
    var busy=new SimulatedNetwork{Busy=true};
    using var other=new Market(folder,"Standard",busy);
    other.Refresh(token).GetAwaiter().GetResult();other.Refresh(token).GetAwaiter().GetResult();
    Check(busy.Hits<=2 && busy.Hits>=1 && other.RetryAfter>at,"429 backoff");
    Check(other.Snapshot.Count==0 && other.ForScan().Items.All(i=>i.Chaos==null),"missing league has no cross-league prices");
});
if(args.Contains("--network"))
{
    using var http=new HttpClient{Timeout=TimeSpan.FromSeconds(18)};
    http.DefaultRequestHeaders.UserAgent.ParseAdd("ExileAssist-F9/0.2.0 (private Windows desktop test)");
    var data=await http.GetByteArrayAsync(Feeds.Url(Feeds.DefaultLeague,"Runes"));
    var fresh=Feeds.Parse("Runes",data,DateTimeOffset.UtcNow);
    var actual=fresh.Single(q=>q.Id==english.Id);
    Check(actual.Chaos>0,"online quote");
    Console.WriteLine("Network OK, "+fresh.Length+" runes, "+actual.Name+" "+Book.Amount(actual.Chaos)+" Chaos.");
}
Console.WriteLine($"PASS {checks} checks. Windows input and desktop composition require a Windows PC.");
return;
sealed class SimulatedNetwork : HttpMessageHandler
{
    public int Hits,High,Tags;
    int running;
    public bool Fail,Busy;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
    {
        Interlocked.Increment(ref Hits);
        if(request.Headers.Contains("If-None-Match"))Interlocked.Increment(ref Tags);
        int active=Interlocked.Increment(ref running);
        lock(this)High=Math.Max(High,active);
        try
        {
            await Task.Delay(2,token);
            if(Fail)throw new HttpRequestException("test offline");
            var res=new HttpResponseMessage(Busy?System.Net.HttpStatusCode.TooManyRequests:System.Net.HttpStatusCode.NotModified);
            if(Busy)res.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMinutes(10));
            return res;
        }
        finally{Interlocked.Decrement(ref running);}
    }
}
