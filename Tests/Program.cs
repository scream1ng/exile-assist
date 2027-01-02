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
if(Environment.GetEnvironmentVariable("HIDEOUT") is string first && Environment.GetEnvironmentVariable("WALK") is string second)Group("Two actual hideout views",()=>{
    var a=Frame.Load(first);var b=Frame.Load(second);
    int errors=0;
    foreach(var (w,h) in new[]{(1366,940),(1920,1080),(2560,1440),(3840,2160)}){
        byte[] Place(Frame f,int off){
            var data=new byte[w*h*4];
            for(int j=0;j<f.H;j++)Buffer.BlockCopy(f.Pixels,j*f.W*4,data,((j+(h-920)/2+off)*w+(w-1310)/2+off)*4,f.W*4);
            return data;
        }
        int l=(w-1310)/2,t=(h-920)/2;
        foreach(int shift in new[]{0,1,3}){
            var one=Place(a,0);var two=Place(b,shift);
            foreach(bool rev in new[]{false,true}){
                var m=new MapMemory(w,h);
                int dx=-32+shift,dy=220+shift;
                m.Update(rev?two:one);
                m.Add(l+258+(rev?dx:0),t+389+(rev?dy:0),one);
                m.Suspend();
                Check(m.Count==1 && !m.Located && m.Visible==0,"paused map keeps pins hidden");
                m.Update(rev?one:two);
                var pos=m.At(0);
                int ex=l+258+(rev?0:dx),ey=t+389+(rev?0:dy);
                if(!pos.Visible||Math.Abs(pos.X-ex)>3||Math.Abs(pos.Y-ey)>3){
                    Console.WriteLine($"miss {w} {shift} {rev} {pos.Visible} delta {pos.X-ex},{pos.Y-ey}");errors++;
                }
            }
        }
    }
    Check(errors==0,$"{errors} real-view misses out of 24");
});
if(Environment.GetEnvironmentVariable("PAIR_ONLY")=="1")return;
if(Environment.GetEnvironmentVariable("SHOALS") is string shore)Group("Bleached Shoals movement",()=>{
    foreach(var path in shore.Split(';')){
        var image=Frame.Load(path);
        int w=image.W,h=image.H;
        var map=new MapMemory(w,h);
        var pixels=new byte[w*h*4];
        map.Update(image.Pixels);
        int x0=w/3,y0=h/2;
        for(int i=0;i<18;i++)map.Add(x0+40*i,y0,image.Pixels);
        var timer=new Stopwatch();
        int errors=0,jerks=0,prevX=0,prevY=0;
        for(int f=1;f<=100;f++){
            int d=Math.Min(f,100-f),dx=6*d,dy=3*d;
            Array.Clear(pixels);
            for(int j=0;j<h-dy;j++)Buffer.BlockCopy(image.Pixels,j*w*4,pixels,((j+dy)*w+dx)*4,(w-dx)*4);
            if(f%13==0)Array.Clear(pixels);
            timer.Start();map.Update(pixels);timer.Stop();
            var pt=map.At(0);int ex=pt.X-x0-dx,ey=pt.Y-y0-dy;
            if(!pt.Visible||Math.Abs(ex)>2||Math.Abs(ey)>2)errors++;
            if(Math.Abs(ex-prevX)>2||Math.Abs(ey-prevY)>2)jerks++;
            prevX=ex;prevY=ey;
        }
        Console.WriteLine($"{w}x{h} {timer.ElapsedMilliseconds}ms / 100 frames, errors {errors}, jumps {jerks}");
        Check(errors<=1 && jerks<=2,"only one possible missed frame at reversal");
        Check(map.Count==18 && Math.Abs(prevX)<=2 && Math.Abs(prevY)<=2,"return to origin");
    }
});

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
    s.ShowNotice(15);Check(s.ScanActive,"message retains scan");
    Check(s.Press(Session.F9,20) && !s.Visible && !s.ScanActive,"repeat closes scan");
    s.ShowNotice(21);Check(s.Visible && !s.ScanActive,"message alone hides rates");
    Check(s.Press(Session.F9,22) && s.ScanActive,"scan after a message");
    s.Focus(game,12010);Check(s.Visible,"new scan lifetime");
    s.Focus(game,12022);Check(!s.Visible && !s.ScanActive,"timeout");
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
    Check(s.Press(0x76,15003) && s.ScanActive,"rebind");
    Check(s.Press(0x76,15004) && !s.Visible,"second F7 closes rebound scan");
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
        ui.Choose((int)next);Check(ui.Mode==next,"menu currency choice");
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
Group("Runeshape runes that carry over",()=>{
    Check(Runeshapes.Find("1x Greater Exalted Orb")?.Single(r=>r.Length==4).SequenceEqual(["Oath","Arcane","Bond","Prismatic"])==true,"recipe order");
    Check(Runeshapes.Find("lx Aldur’s Saga")!=null && Runeshapes.Find("1x Mirror of Nothing")==null,"recipe without a price and unknown recipe");
    Check(Runeshapes.Tier("Opulent").rank>Runeshapes.Tier("Power").rank && Runeshapes.Tier("Oath").rank>Runeshapes.Tier("Moon").rank,"tier order");
    RuneRow Row(int y,string rune,int slot=1)=>new([new(100,y,46,46),new(154,y,46,46)],[slot==0,slot==1],slot==1?["Fire",rune]:[rune,"Fire"],y+23);
    Check(Runeshapes.Agree([Row(100,"Bond"),Row(200,"Moon")]).Count==2 && Runeshapes.Agree([Row(100,"Bond"),Row(200,"Moon",0)]).Count==0,"rows must agree on the slot");
    var longer=new RuneRow([new(100,300,46,46),new(154,300,46,46),new(208,300,46,46)],[false,true,false],["Fire","Time","Cold"],323);
    Check(Runeshapes.Agree([longer,Row(100,"Bond")]).Count==2 && Runeshapes.Agree([longer,Row(100,"Bond",0)]).Count==0,"recipes of different lengths");
    var open=Row(400,"Power") with{Gold=[false,false]};
    var filled=Runeshapes.Agree([Row(100,"Bond"),longer,open]);
    Check(filled.Count==3 && filled.Single(r=>r.Runes[1]=="Power").Gold[1] && Runeshapes.Agree([Row(100,"Bond"),open]).Count==0,"clear rows complete an unclear one");
    var card=new Frame(800,600,new byte[800*600*4]);
    void Fill(int x,int y,int w,int h,byte r,byte g,byte b){
        for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++){int k=(j*800+i)*4;card.Pixels[k]=b;card.Pixels[k+1]=g;card.Pixels[k+2]=r;card.Pixels[k+3]=255;}
    }
    Fill(100,300,650,140,190,173,145);
    for(int i=0;i<6;i++){
        int x=112+i*76;
        if(i==4)Fill(x-4,304,71,71,200,160,40);
        Fill(x,308,63,63,60,45,30);Fill(x+3,311,57,57,215,200,170);
    }
    // The last two-line card can arrive as one tall strip that sits a little low.
    foreach(int y in new[]{305,315,320})
        Check(Runeshapes.Read(card,new(110,y,0,138),Runeshapes.Find("3x Greater Chaos Orb")!) is {} tall && tall.Gold[4] && tall.Gold.Count(g=>g)==1 && tall.Runes[4]=="Opulent","last tall card "+y);
    using var ui=new Renderer();
    bool Violet(params RuneRow[] rows){
        using var map=ui.Live(new Result(960,640,book.League,[]){Runes=[..rows]},null,at);
        return map.Pixels.Any(p=>p.Alpha>240 && p.Red==0xC7 && p.Green==0x9B && p.Blue==0xFF);
    }
    Check(Violet(Row(100,"Bond"),Row(200,"Moon")),"best rune is violet");
    Check(!Violet(Row(100,"Bond"),Row(200,"Time")),"no violet on a tie");
    Check(!Violet(Row(100,"Moon"),Row(200,"Fire")),"no violet when nothing is worth carrying");
    ui.Choose(13);
    Check(!Violet(Row(100,"Bond"),Row(200,"Moon")),"highlight switch");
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
Group("Campaign, profiles, log changes and HUD",()=>{
    var d=new Coach();var v=new GuideView(d);
    var file=Path.Combine(output,"log.txt");
    File.WriteAllText(file,"[INFO Client 2] [SCENE] Set Source [Clearfell Encampment]\r\n[INFO Client 2] : Friend (Warrior) is now level 7\n[INFO Client 2] : Oak (Master at Arms) is now level 53\r\n[DEBUG Client 2] Generating level 2 area \"G1_2\" with seed 44\n");
    var reader=new LogReader();var batch=reader.Tail(file,"Oak");
    Check(batch.Zone=="Clearfell" && batch.Level==53 && batch.Candidate=="Oak","zone and profile");
    Check(reader.Tail(file,"Oak").Zone==null,"idle");
    File.AppendAllText(file,"[INFO Client 2] [SCENE] Set Source [The Gre");
    Check(reader.Tail(file,"Oak").Zone==null,"fragment");
    File.AppendAllText(file,"lwood]\n[INFO Client 2] #Party: You have entered Keth.\n");
    Check(reader.Tail(file,"Oak").Zone=="The Grelwood","fragment parsed");
    File.WriteAllText(file,"[INFO Client 2] : You have entered Keth.\n");
    Check(reader.Tail(file,"Oak").Zone=="Keth","truncated log");
    Check(reader.Tail(file+"-missing","Oak").Status!="Connected","missing log");
    foreach(int m in new[]{0,1,2}){
        var walk=new Coach{Mode=m};
        foreach(var group in walk.Route().GroupBy(o=>o.Stop)){
            var first=group.First();walk.Enter(first.Zone);
            Check(walk.Current.Stop==first.Stop,$"route {m} {first.Stop} {first.Zone} got {walk.Current.Zone} {walk.Current.Stop}");
            Check(walk.P.Done.Count==0,"no fake confirmations");
        }
        foreach(int a in Enumerable.Range(1,6))Check(walk.Route().Any(x=>x.Act==a),"all acts");
    }
    foreach(var step in Coach.All){
        if(step.Mode>2)continue;
        var single=new Coach{Mode=2};single.Enter(step.Zone);
        Check(single.Current.Zone==step.Zone && single.Current.Act==step.Act,"direct entry "+step.Zone);
        Check(step.Lines.Length<5 && step.Lines.All(x=>x.Length is >4 and <80),"line length");
    }
    d.Select("Oak");d.Enter("Clearfell");d.P.Level=53;
    var beira=d.P.Cursor;
    d.Enter("Clearfell Encampment");Check(d.P.Cursor==beira,"temporary portal");
    d.Enter("Clearfell");d.Hints=true;
    d.Observe(["Beira of the Rotten Pack"]);Check(d.Hint=="","name alone ignored");
    d.Observe(["Beira defeated"]);Check(d.Hint!=""&&d.P.Done.Count==0,"only suggest");
    d.Toggle(beira);Check(d.Current.Bonus=="+10% cold res","reward separate");
    d.Enter("The Grelwood");Check(!d.P.Done.Contains(beira+1),"bonus not inferred");
    d.Enter("Shoreline Hideout");Check(d.Paused,"hide out of campaign");
    d.Select("Guest");Check(d.P.Done.Count==0 && d.P.Level==0,"guest isolated");
    d.Select("Oak");var save=Path.Combine(output,"test.json");d.Save(save);var loaded=Coach.Load(save);
    Check(loaded.P.Done.SetEquals([beira])&&loaded.P.Level==53,"saved named progress");
    d.Log="Connected";d.Enter("Clearfell");d.Jump(beira);d.Toggle(beira);v.Follow();
    using var render=new Renderer();
    void Write(string name,SKBitmap b){using(b)using(var outFile=b.Encode(SKEncodedImageFormat.Png,100))File.WriteAllBytes(Path.Combine(output,name+".png"),outFile.ToArray());}
    var rateTime=DateTimeOffset.UtcNow;
    var currency=new Quote("Currency","chaos","Chaos Orb","","","",false,1,rateTime){DivineRate=27.5m,ExaltedRate=.08m};
    v.Rates=ExchangeRates.From(new("league",[currency]));
    Check(v.Rates==new ExchangeRates(27.5m,12.5m,rateTime),"currency conversion direction");
    Check(ExchangeRates.From(new("other",[]))==null,"empty league has no rates");
    Check(ExchangeRates.From(new("league",[currency with{ExaltedRate=0}]))?.ChaosExalted==null,"zero rate unavailable");
    Check(v.Rates!.Expired(rateTime.AddHours(25)) && v.Rates.Cached(rateTime.AddHours(1)),"rate freshness");
    foreach(float k in new[]{.85f,1f,1.25f,2f}){
        using var idle=render.Strip(k,d,true,"3 pins","F9");
        using var active=render.Strip(k,d,true,"3 pins","F9",true,true,v.Rates);
        Check(idle.Width==active.Width && active.Height==(int)Math.Round(64*k),"fixed scan width");
        Check(active.GetPixel((int)(346*k),(int)(30*k)).Green>150,"scan underline");
        Check(active.GetPixel(1,(int)(46*k)).Alpha>0,"shared outer edge");
    }
    Write("idle",render.Strip(1,d,true,"3 pins","F9"));
    Write("scan",render.Strip(1,d,true,"3 pins","F9",false,true,v.Rates));
    Write("cached",render.Strip(1,d,true,"Loading prices","F7",false,true,v.Rates,true));
    Write("offline",render.Strip(1,d,true,"No match","F9",false,true));
    Write("top",render.Strip(1.5f,d,true,"Running","F9"));
    Write("bottom",render.Strip(1.5f,d,false,"Running","F9"));
    for(int i=0;i<=4;i++){
        v.Tab=i;
        Write("page"+i,render.Panel(1.25f,v,Feeds.DefaultLeague,"F9",new("0.8.18 beta",UpdatePhase.Idle),-1));
    }
    Check(v.Hit(40,141)==60&&v.Hit(72,141)==70,"checklist controls");
    v.Click(55);Check(v.Act==6,"act six");v.Click(56);Check(v.List().All(x=>x.Bonus!=""),"bonus filter");
    v.Tab=2;Check(v.Hit(290,230)==90&&v.Hit(456,170)==39,"campaign controls");
    v.Click(v.Hit(480,220));Check(d.Mode==2,"pick completionist");
    v.Click(v.Hit(365,75));Check(v.Tab==3,"appearance tab");
    v.Click(v.Hit(245,130));Check(d.Size==0,"select small bar");
    v.Click(v.Hit(360,220));Check(d.Bar==1,"collapse bar");
    v.Click(v.Hit(465,75));Check(v.Tab==5,"App tab");
    var settings=v.App;
    settings.State="24/24 categories · 1470 entries";settings.Auto=true;
    settings.Choices=[Feeds.DefaultLeague,"Standard","Hardcore","four","five","six"];
    void AppPreview(string name)=>Write(name,render.Panel(1.25f,v,Feeds.DefaultLeague,"F9",new("0.8.18 beta",UpdatePhase.Current,"10:12"),-1));
    AppPreview("app");
    Check(v.Hit(260,176)==111 && v.Hit(350,176)==112 && v.Hit(440,176)==113,"scan keys and help");
    Check(v.Hit(400,222)==114 && v.Hit(495,268)==125 && v.Hit(415,373)==7,"refresh and updates");
    settings.Busy=true;Check(v.Hit(420,222)==-1,"refresh disabled");settings.Busy=false;
    settings.Navigate(v.Hit(350,130));Check(v.Hit(280,199)==121,"league picker");
    settings.Navigate(v.Hit(390,123));Check(settings.Offset==5&&v.Hit(310,160)==120&&v.Hit(280,199)==-1,"league pages");
    settings.Navigate(v.Hit(460,123));Check(settings.Page==AppPage.Main,"league back");
    settings.Navigate(v.Hit(470,176));Check(v.Hit(400,271)==112,"help switch to F7");settings.Reset();
    settings.Navigate(v.Hit(410,314));Check(v.Hit(410,314)==-1 && v.Hit(400,271)==118,"exit needs second click");
    v.Click(v.Hit(100,77));Check(v.Tab==0&&settings.Page==AppPage.Main,"cancel exit on navigation");
    Console.WriteLine($"{Coach.All.Length} objectives, {Coach.All.Select(x=>x.Zone).Distinct().Count()} zones");
});
Group("F11 tap, hold and cancellation",()=>{
    var key=new PinPress();
    key.Begin(7,100);
    key.Begin(8,220);
    Check(key.Poll(1099,true,true)==PinPress.Result.None && key.Active,"no early clear");
    Check(key.Poll(1099,false,true)==PinPress.Result.Single && key.Number==7,"tap locks original number");
    key.Begin(0,1200);
    Check(key.Poll(1201,false,true)==PinPress.Result.Single&&key.Number==0,"empty tap has no target");
    foreach(int n in new[]{0,11}){
        key.Begin(n,2000);
        Check(key.Poll(3000,true,true)==PinPress.Result.ClearAll,"one second clears anywhere");
        Check(key.Poll(3100,false,true)==PinPress.Result.None,"release after hold ignored");
        key.Begin(n,4000);
        Check(key.Poll(5100,true,false)==PinPress.Result.None&&!key.Active,"cancel on focus loss");
        Check(key.Poll(5300,false,true)==PinPress.Result.None,"no stale removal");
    }
    key.Begin(13,6000);
    Check(key.Poll(7200,false,true)==PinPress.Result.Single,"late timer cannot clear all after release");
    key.Begin(9,7500);key.Cancel();
    Check(key.Poll(9000,true,true)==PinPress.Result.None,"zone change cancels hold");
});
Group("Permanent bonuses, migration and act exits",()=>{
    int[] totals=[6,5,7,9,4,2];
    var d=new Coach();
    Check(Coach.All.Length==171&&Coach.All[105].Action.Contains("Blind Beast")&&Coach.All[106].Action.Contains("potion"),"legacy boundary");
    var old=Path.Combine(output,"legacy.json");
    File.WriteAllText(old,"""{"Profile":"Guest","Saves":{"Guest":{"Cursor":106,"Done":[5,105,106,168],"Visited":[12,23]},"Second":{"Cursor":167,"Done":[0,167]}}}""");
    var migrated=Coach.Load(old);
    Check(migrated.P.Cursor==108&&migrated.P.Done.SetEquals([5,105,108,170])&&migrated.P.Visited.SetEquals([12,23]),"old save retained");
    migrated.Save(old);migrated=Coach.Load(old);migrated.Select("Second");
    Check(migrated.P.Cursor==169&&migrated.P.Done.SetEquals([0,169]),"second save migrates once");
    var rewards=Coach.All.Where(o=>o.Bonus!="").ToArray();
    Check(rewards.Count(o=>o.Bonus=="+2 passive pts")==12,"24 points");
    Check(rewards.Count(o=>o.Bonus=="+30 Spirit")==2&&rewards.Count(o=>o.Bonus=="+40 Spirit")==1,"100 spirit");
    Check(rewards.Where(o=>!d.Route().Contains(o)).Select(o=>o.Zone).SequenceEqual(["Temple of Chaos"]),"recommended includes every reward but the temple");
    foreach(int act in Enumerable.Range(1,6)){
        var acts=Coach.Rewards(act);
        Check(acts.Length==totals[act-1],"act "+act+" total "+acts.Length);
        var walk=new Coach();
        var final=Coach.All.Last(o=>o.Act==act);
        walk.Jump(final.Id);
        foreach(var r in acts)walk.Toggle(r.Id);
        Check(walk.Missing(act)==0,"clear after claiming");
        var view=new GuideView(walk){Tab=4};view.Act=act;view.Bonuses=true;
        walk.Mode=0;Check(view.List().Length==acts.Length,"all modes");
        view.Click(85);Check(view.List().Length==0,"filter");
        walk.Toggle(acts[0].Id);Check(view.List().Length==1,"undo");
    }
    using var ui=new Renderer();
    var v=new GuideView(d){Tab=4};v.Act=4;v.Bonuses=true;
    v.Click(v.Hit(44,141));Check(d.Missing(4)==8,"confirm first");
    void Show(string name){using var snap=ui.Panel(1.25f,v,Feeds.DefaultLeague,"F9",new("0.8.18",UpdatePhase.Idle),-1);using var enc=snap.Encode(SKEncodedImageFormat.Png,100);File.WriteAllBytes(Path.Combine(output,name+".png"),enc.ToArray());}
    Show("permanent");
    v.Click(84);v.Click(70);Check(v.Detail>=0&&Coach.All[v.Detail].Details.Contains("Rakiata"),"defence options");Show("details");
    v.Click(87);Check(v.Detail<0&&d.Missing(4)==7,"claim in details");
});
Group("Saved progress and step order",()=>{
    var path=Path.Combine(output,"damaged.json");
    File.Delete(path+".unreadable");File.WriteAllText(path,"{\"Saves\":{\"Oak\":{\"Do");
    var d=Coach.Load(path);Check(d.SaveError,"damaged save reported");
    d.Toggle(3);d.Save(path);
    Check(!d.SaveError && Coach.Load(path).P.Done.SetEquals([3]),"new progress saved");
    Check(File.ReadAllText(path+".unreadable").Contains("Oak"),"unreadable progress kept");
    d.Save(path);Check(File.ReadAllText(path+".unreadable").Contains("Oak"),"second save leaves the copy");
    var halls=Coach.All.Where(o=>o.Zone=="Halls of the Dead").ToArray();
    var walk=new Coach();walk.Jump(halls[0].Id);walk.Toggle(halls[1].Id);
    Check(walk.Next()==halls[2].Action,"next skips a confirmed step");
    walk.Toggle(halls[0].Id);Check(walk.Current==halls[2],"confirming moves to an open step");
    walk.Move(-1);Check(walk.Current==halls[1],"Back still visits confirmed steps");
    walk.Jump(Coach.All.Last().Id);walk.Toggle(Coach.All.Last().Id);Check(walk.Current==Coach.All.Last(),"last step stays");
});
// The second row after the current step: another step here, or the next area.
static string Onward(Coach d,bool way=false)=>d.Rest().Skip(1).FirstOrDefault()?.Action??(d.Ahead() is {} a?d.Go(a,way):"");
Group("Step guide fits its text",()=>{
    using var render=new Renderer();
    SKBitmap Guide(Coach d,string name="")
    {
        var b=render.Strip(1.5f,d,false,"Running","F9");
        if(name!="")using(var f=b.Encode(SKEncodedImageFormat.Png,100))File.WriteAllBytes(Path.Combine(output,name+".png"),f.ToArray());
        return b;
    }
    static bool Mint(SKColor p)=>p.Green>200 && p.Red<140 && p.Blue>150;
    // Pixels between the text and the right border stay empty, so nothing is cut off.
    static bool Clear(SKBitmap b)=>Enumerable.Range(8,b.Height-16).All(y=>Enumerable.Range(b.Width-17,12).All(x=>b.GetPixel(x,y).Green<90));
    foreach(var step in Coach.All){
        var d=new Coach{Mode=2};d.Enter(step.Zone);d.Jump(step.Id);
        using var here=Guide(d);d.Zone="Elsewhere";using var away=Guide(d);
        Check(here.Width<=915 && away.Width<=915 && Clear(here) && Clear(away),"guide width on step "+step.Id);
    }
    var clear=new Coach();clear.Enter("Clearfell");
    using(var b=Guide(clear,"guide-clearfell")){
        Check(b.Width<800,"short step is narrow");
        Check(Onward(clear)=="Go to The Grelwood" && b.Height==116,"where to go after this area");
        Check(Enumerable.Range(0,b.Width).Any(x=>Enumerable.Range(50,22).Any(y=>Mint(b.GetPixel(x,y)))),"next step shows its reward");
    }
    clear.Hint="Possible completion   ·   F4 to confirm";using(var b=Guide(clear,"guide-hint"))Check(Clear(b),"hint fits");
    clear.Hint="";clear.Move(1);using(var b=Guide(clear,"guide-second"))Check(Clear(b) && clear.Next()==Onward(clear),"second step fits");
    clear.Zone="Mud Burrow";using(var b=Guide(clear,"guide-travel"))Check(b.Height==116 && Clear(b),"how to get back, no reminder in another area");
    clear.Zone="Clearfell";
    // Every step of an area and the way out are on screen without pressing anything.
    foreach(var stop in Coach.All.Where(o=>o.Mode<=1).GroupBy(o=>o.Stop)){
        var d=new Coach();d.Enter(stop.First().Zone);d.Jump(stop.First().Id);
        Check(d.Rest().Select(o=>o.Id).SequenceEqual(stop.Skip(1).Select(o=>o.Id)) && (d.Ahead()!=null || stop.Key==Coach.All.Last().Stop),"whole area listed "+stop.Key);
        using var b=Guide(d);int rows=d.Shown().Sum(o=>o.Lines.Length);if(d.First!=null)rows+=2;else if(d.Ahead()!=null && d.Leaving(rows))rows++;Check(rows<=3,"short enough "+stop.First().Zone);
        Check((stop.All(o=>o.Folded || d.Shown().Contains(o)) || stop.First().Zone=="Journey's End" && d.Shown().Single()==stop.First()) && !stop.First().Folded,"nothing left out "+stop.Key);
        Check(b.Height==(int)Math.Round((rows==1?32:11+22*rows)*1.5),"all rows drawn "+stop.Key);
    }
    var kin=new Coach();kin.Enter("Isle of Kin");using(var b=Guide(kin,"guide-kin"))Check(Clear(b),"longest list fits");
    foreach(var o in Coach.All.Where(o=>o.Zone=="Clearfell"))if(!clear.P.Done.Contains(o.Id))clear.Toggle(o.Id);
    Check(clear.Current.Zone=="The Grelwood","ticking both steps moves on");
    var end=new Coach();end.Jump(Coach.All.Last().Id);Check(Onward(end)=="","nowhere after the last step");
    var manor=new Coach();manor.Enter("Ogham Manor");
    Check(Onward(manor).Contains("Count Geonor"),"the last boss is not hidden");using(var b=Guide(manor,"guide-manor"))Check(Clear(b),"manor fits");
    manor.Move(1);Check(manor.Next().Contains("Count Geonor") && Onward(manor)=="Go to Clearfell Encampment","then the way out");
    // Never point to another area while a step after the next one is still open here.
    foreach(var step in Coach.All){
        var d=new Coach{Mode=2};d.Jump(step.Id);
        int left=Coach.All.Count(o=>o.Stop==step.Stop && o.Id>step.Id);
        Check(left<2 || !Onward(d).StartsWith("Go to ") || Coach.All.Any(o=>o.Stop==step.Stop && o.Id>step.Id && o.Action==Onward(d)),"hidden step after "+step.Id);
    }
    // One thing at a time: no choices in any step, and a side area is the next step with the area after it below.
    Check(!Coach.All.Any(o=>(o.Action+o.How).Contains("optional",StringComparison.OrdinalIgnoreCase)),"no optional wording");
    foreach(var step in Coach.All){
        var d=new Coach{Mode=2};d.Jump(step.Id);
        if(d.Upcoming() is not {} n || n.Stop==step.Stop || !Coach.Optional(n))continue;
        Check(d.Next()=="Go to "+n.Zone && Onward(d)==d.Next(),"way on after "+step.Id);
    }
    foreach(string zone in new[]{"Hunting Grounds","Ogham Farmlands","Keth","Deshar","Aggorat"})Check(!Coach.Optional(Coach.All.First(o=>o.Zone==zone)),"main path through "+zone);
    Check(Coach.All.Where(Coach.Optional).All(o=>o.Mode>0) && Coach.All.Where(Coach.Optional).Select(o=>o.Zone).Distinct().Count()==18,"optional area names match the route");
    var ruins=new Coach();ruins.Enter("Jungle Ruins");
    Check(Onward(ruins)=="Go to Venom Crypts","the bonus area comes first");using(var b=Guide(ruins,"guide-ruins1"))Check(Clear(b),"both ways fit");
    ruins.Finish();Check(ruins.Next()=="Go to Venom Crypts","one next step in the ruins");using(var b=Guide(ruins,"guide-ruins2"))Check(Clear(b),"ruins fit");
    ruins.Finish();using(var b=Guide(ruins,"guide-ruins3"))Check(ruins.Away && Clear(b) && b.Height==116,"how to get to the crypts");
    ruins.Enter("Infested Barrens");Check(ruins.Current.Zone=="Infested Barrens","optional area can be skipped");
    var ring=new Coach();ring.Jump(Coach.All.First(o=>o.Action.StartsWith("Collect the Count")).Id);ring.Zone=ring.Current.Zone;using(var b=Guide(ring,"guide-ring"))Check(Clear(b),"ring fits");
    var leave=new Coach();leave.Jump(Coach.All.Last(o=>o.Act==1).Id);
    using(var b=Guide(leave,"guide-leave"))Check(Clear(b) && leave.Next()=="Go to Vastiri Outskirts","act exit shows the way on");
    var wide=new Coach();wide.Enter("Volcanic Warrens");wide.Jump(Coach.All.First(o=>o.Zone=="Halls of the Dead").Id);wide.Zone="";
    using(Guide(wide,"guide-long")){}
});
Group("Items to hand in, without ticking",()=>{
    Check(Coach.All.Where(Coach.Handin).Select(o=>o.Zone).SequenceEqual(["Freythorn","Ogham Farmlands","Ogham Village","Deshar","The Spires of Deshar","Venom Crypts","The Molten Vault","Journey's End","Journey's End","The Excavation","Heart of the Tribe","The Cisterns","The Grand Arena","Nexus of Nightmare"]),"hand-in steps");
    using var render=new Renderer();
    void Show(Coach d,string name){using var b=render.Strip(1.5f,d,false,"Running","F9");using var f=b.Encode(SKEncodedImageFormat.Png,100);File.WriteAllBytes(Path.Combine(output,name+".png"),f.ToArray());}
    var d=new Coach();foreach(string z in new[]{"Ziggurat Encampment","Jungle Ruins","Venom Crypts"})d.Enter(z);
    Check(d.Current.Action.Contains("corpse"),"item first");
    d.Enter("Jungle Ruins");Check(d.Current.Action.Contains("Servi") && !d.Away && d.Next()=="Go to Infested Barrens","out of the crypts");Show(d,"guide-servi");
    d.Enter("Venom Crypts");Check(d.Current.Action.Contains("corpse"),"back in for the item");
    d.Enter("Ziggurat Encampment");Check(d.Current.Action.Contains("Servi") && !d.Away,"still shown in town");
    d.Enter("Jungle Ruins");Check(d.Current.Zone=="Infested Barrens" && d.P.Done.Count==0,"on with the story after town");Show(d,"guide-servi-after");
    d.Enter("Ziggurat Encampment");Check(d.Current.Zone=="Infested Barrens","not asked again");
    d.Enter("Infested Barrens");Check(!d.Away,"story goes on");
    var direct=new Coach();foreach(string z in new[]{"Jungle Ruins","Venom Crypts","Jungle Ruins","Infested Barrens"})direct.Enter(z);
    Check(direct.Current.Zone=="Infested Barrens","hand-in can be skipped");
    var back=new Coach();foreach(string z in new[]{"Jungle Ruins","Venom Crypts"})back.Enter(z);back.Jump(Coach.All.Last(o=>o.Zone=="Jungle Ruins" && o.Stop<back.P.Furthest).Id);back.Zone="";
    back.Enter("Jungle Ruins");Check(back.Current.Action.Contains("Servi"),"saved progress from the older version");
    var town=new Coach();foreach(string z in new[]{"Ziggurat Encampment","Jungle Ruins","Venom Crypts","Ziggurat Encampment"})town.Enter(z);
    Check(town.Finish() && town.Current.Zone=="Infested Barrens","can be ticked in town");
    var gul=new Coach();foreach(string z in new[]{"The Ardura Caravan","Deshar","Path of Mourning","The Spires of Deshar","The Ardura Caravan"})gul.Enter(z);
    Check(gul.Current.Action.Contains("talk to Asala") && !gul.Away,"Asala after Tor Gul");
    gul.Enter("Path of Mourning");Check(gul.Current.Action.Contains("Tor Gul"),"a story step is never skipped");
    gul.Enter("The Spires of Deshar");Check(gul.Current.Action.Contains("statues"),"back in the Spires");
    gul.Enter("Dreadnought");Check(gul.Current.Zone=="The Dreadnought" && !gul.Away,"on to the Dreadnought");
    // Every hand-in shows in its town and never blocks the next story area.
    string[] towns=["Clearfell Encampment","The Ardura Caravan","Ziggurat Encampment","Kingsmarch","The Hideaway"];
    foreach(var o in Coach.All.Where(o=>Coach.Handin(o) && o.Act<6)){
        var x=new Coach();x.Jump(o.Id);x.P.Visited.Add(o.Stop);x.P.Furthest=o.Stop;x.Zone=o.Zone;
        x.Enter(towns[o.Act-1]);Check(x.Current==o && !x.Away,"hand-in in town "+o.Zone);
        var story=x.Route().First(s=>s.Stop>o.Stop);if(Coach.All.Count(s=>s.Zone==story.Zone)==Coach.All.Count(s=>s.Stop==story.Stop)){x.Enter(story.Zone);Check(x.Current.Stop==story.Stop,"story after "+o.Zone);}
    }
});
Group("Playing through without ticking",()=>{
    using var render=new Renderer();
    void Show(Coach d,string name){using var b=render.Strip(1.5f,d,false,"Running","F9");using var f=b.Encode(SKEncodedImageFormat.Png,100);File.WriteAllBytes(Path.Combine(output,name+".png"),f.ToArray());}
    string[] towns=["Clearfell Encampment","The Ardura Caravan","Ziggurat Encampment","Kingsmarch","The Hideaway","Corrupted Expanse"];
    // No row is squeezed to fit, in the area, on the way there or with a finished optional area before it.
    List<string> wide=[];
    // The release build measures text up to 2% wider than a Mac, so a Mac keeps 4% free and the build 2%.
    void Row(string text,float size,bool strong,float limit){limit*=OperatingSystem.IsMacOS()?.96f:.98f;if(render.Length(text,size,strong)>limit)wide.Add($"{render.Length(text,size,strong):0}/{limit} {text}");}
    float Room(string reward)=>reward==""?486:477-Math.Min(190,render.Length(reward,13,true));
    foreach(int mode in new[]{0,1,2})foreach(var step in Coach.All.Where(o=>o.Mode<=mode)){
        var d=new Coach{Mode=mode};d.Jump(step.Id);
        for(int i=0;i<step.Lines.Length;i++){string reward=i==step.RewardLine?d.Gain(step):"";Row(step.Lines[i],i==0 || Coach.Handin(step)?15:13,i==0 || Coach.Handin(step),Room(reward));}Row(d.Go(step),15,true,Room(d.Reward(step)));Row(d.How(step),13,false,486);
        bool here=d.Upcoming() is {} n && n.Stop==step.Stop;
        if(d.Ahead() is {} exit)Row(d.Leave(exit),13,false,486);
    }
    // Act 4 from island to island: what to hand in first, then where to sail.
    void Sail(string path){
        var d=new Coach();d.Enter("The Black Chambers");
        foreach(string z in path.Split('|')){
            d.Enter(z);if(d.Errands() is not {} rows)continue;
            Check(rows.Count is 2 or 3,"short enough in "+z);
            for(int i=0;i<rows.Count;i++)Row(rows[i].Text,i==0?15:13,i==0,Room(rows[i].Bonus));
        }
    }
    var boat=new Coach();boat.Enter("The Black Chambers");
    string[] At(string path){foreach(string z in path.Split('|'))boat.Enter(z);return boat.Errands()?.Select(x=>x.Text).ToArray()??[];}
    Check(At("Kingsmarch").Length==0 && boat.Current.Action.Contains("Boat Charter"),"act 4 starts with the charter");
    var r=At("Kedge Bay|Journey's End");Check(boat.Shown().Count==1 && !boat.Leaving(3),"ingots first");Show(boat,"guide-journey1");
    r=At("Kingsmarch");Check(r.Length==3 && r[0].StartsWith("Ingots to Dannig") && r[1].Contains("map piece") && r[2].StartsWith("Go to Journey's End"),"first trip to town");Show(boat,"guide-journey2");
    var tick=new Coach();foreach(string z in new[]{"The Black Chambers","Kingsmarch","Kedge Bay","Journey's End","Kingsmarch"})tick.Enter(z);tick.Finish();Check(tick.Away && tick.Errands()!.Any(x=>x.Text=="Go to Kedge Bay → Journey's End") && !tick.Errands()!.Any(x=>x.Text.Contains("Tujen")),"ingots ticked in town");
    At("Kedge Bay");Check(boat.Away && boat.Current.Zone=="Journey's End","back with the spikes");
    At("Journey's End");Check(!boat.Away && boat.Current.Action.Contains("Omniphobia"),"spikes next");
    At("Kedge Bay");Check(!boat.Away,"not sent back into the ship");
    r=At("Kingsmarch");Check(r[0].Contains("Tujen") && r[1].Contains("map piece") && r[2]=="Go to Isle of Kin (island 2 of 7)","second trip to town");Show(boat,"guide-journey3");
    r=At("Isle of Kin|Volcanic Warrens|Kingsmarch");Check(r[0].Contains("map piece to Dannig") && r[1]=="Go to Eye of Hinekora (island 3 of 7)","piece from the Isle of Kin");Show(boat,"guide-town");
    r=At("Jiquani's Machinarium|Ziggurat Encampment|Kingsmarch");Check(boat.Current.Zone=="Eye of Hinekora" && r[1].Contains("island 3 of 7"),"a visit to act 3 does not start act 4 again");
    r=At("Eye of Hinekora|Halls of the Dead|Trial of the Ancestors|Halls of the Dead|Kingsmarch");Check(r[1]=="Go to Whakapanu Island (island 4 of 7)" && !r.Any(x=>x.Contains("Dannig")),"no piece there, and not back to the trial");
    At("Whakapanu Island|Singing Caverns");Check(boat.Fin,"fin to Ngakanu");Show(boat,"guide-fin");
    r=At("Ngakanu");Check(r[0].Contains("Shark Fin to Kaimana") && r[2].Contains("Shrike Island (island 5 of 7)") && !boat.P.Visited.Contains(Coach.All.First(o=>o.Zone=="Ngakanu").Stop),"early visit to Ngakanu");Show(boat,"guide-ngakanu");
    r=At("Kingsmarch");Check(!r.Any(x=>x.Contains("Fin")),"fin is done");
    r=At("Shrike Island|Abandoned Prison|Solitary Confinement|Kingsmarch");Check(r[0].Contains("all 4 map pieces") && r[2]=="Go to Plunder's Point (island 7 of 7)","all pieces before Plunder's Point");Show(boat,"guide-plunder");
    At("Plunder's Point|Kingsmarch");Check(boat.Errands()==null && boat.Current.Action.Contains("go to Arastas"),"on to Arastas");
    At("Arastas|The Excavation|Kingsmarch");Check(boat.Current.Action.Contains("Rhodri"),"then Rhodri");
    At("Ngakanu");Check(boat.Errands()==null && boat.Current.Zone=="Ngakanu" && !boat.Away,"the story visit to Ngakanu");
    foreach(string path in new[]{"Kingsmarch|Kedge Bay|Journey's End|Kingsmarch|Journey's End|Kingsmarch|Isle of Kin|Kingsmarch|Volcanic Warrens|Kingsmarch|Eye of Hinekora|Kingsmarch|Halls of the Dead|Kingsmarch|Whakapanu Island|Kingsmarch|Singing Caverns|Kingsmarch|Ngakanu|Shrike Island|Kingsmarch|Abandoned Prison|Kingsmarch|Solitary Confinement|Kingsmarch",
        "Kingsmarch|Abandoned Prison|Solitary Confinement|Kingsmarch|Shrike Island|Kingsmarch|Whakapanu Island|Singing Caverns|Kingsmarch|Kedge Bay|Kingsmarch|Journey's End|Kingsmarch|Journey's End|Kingsmarch|Isle of Kin|Volcanic Warrens|Kingsmarch|Eye of Hinekora|Halls of the Dead|Trial of the Ancestors|Kingsmarch"})Sail(path);
    var quick=new Coach{Mode=0};foreach(string z in new[]{"The Black Chambers","Kingsmarch","Whakapanu Island","Singing Caverns","Kingsmarch"})quick.Enter(z);Check(quick.Errands()!.Any(x=>x.Text=="Go to Shrike Island (island 2 of 3)"),"three islands in speedrun");
    // A save from before this version that took the early visit for the story one.
    var early=Path.Combine(output,"early.json");var wrong=new Coach();foreach(string z in new[]{"The Black Chambers","Kingsmarch","Whakapanu Island","Singing Caverns"})wrong.Enter(z);
    int nga=Coach.All.First(o=>o.Zone=="Ngakanu").Stop;wrong.P.Visited.Add(nga);wrong.P.Furthest=nga;wrong.P.Cursor=Coach.All.First(o=>o.Stop==nga).Id;wrong.Save(early);
    var right=Coach.Load(early);Check(!right.P.Visited.Contains(nga) && right.Current.Zone=="Singing Caverns","old save repaired");
    Check(wide.Count==0,"text too long\n"+string.Join('\n',wide.Distinct()));
    // The area list of a real character.
    var real=new Coach();List<string> trail=[];
    foreach(string z in "Keth|The Lost City|Buried Shrines|The Ardura Caravan|Mastodon Badlands|The Bone Pits|The Ardura Caravan|Valley of the Titans|The Titan Grotto|The Ardura Caravan|Deshar|The Ardura Caravan|Deshar|Path of Mourning|The Spires of Deshar|The Ardura Caravan|The Spires of Deshar|The Ardura Caravan|Dreadnought|The Ardura Caravan|Sandswept Marsh|Ziggurat Encampment|Shoreline Hideout|Ziggurat Encampment|Jungle Ruins|The Venom Crypts|Jungle Ruins|Ziggurat Encampment|Jungle Ruins|Infested Barrens|Chimeral Wetlands|Ziggurat Encampment|Chimeral Wetlands|Jiquani's Machinarium".Split('|')){
        string before=real.Next();real.Enter(z);trail.Add(real.Current.Zone+": "+real.Current.Action);
        if(!towns.Contains(z) && !z.EndsWith("Hideout") && z!="Jungle Ruins")Check(!real.Away,"real route in "+z);
    }
    Check(trail[3].StartsWith("Mastodon") && trail[6].StartsWith("Valley") && trail[9].Contains("Zarka all three"),"horn parts in town");
    Check(trail[15].Contains("talk to Asala") && trail[19].Contains("travel with Asala"),"end of act 2");
    Check(trail[25].Contains("venom") && trail[26].Contains("Servi") && trail[27].Contains("Servi") && trail[28].StartsWith("Infested"),"venom on the real route");
    Check(real.Current.Zone=="Jiquani's Machinarium","real route ends right");
    // Every order of the trips that can be done in any order, with a town trip in the middle of each.
    int[][] orders=[[0,1,2],[0,2,1],[1,0,2],[1,2,0],[2,0,1],[2,1,0]];
    foreach(var (town,start,trips,then) in new[]{
        ("The Ardura Caravan","The Halani Gates",new[]{new[]{"Keth","The Lost City","Buried Shrines"},["Mastodon Badlands","The Bone Pits"],["Valley of the Titans","The Titan Grotto"]},"Zarka all three"),
        ("Kingsmarch","The Black Chambers",new[]{new[]{"Whakapanu Island","Singing Caverns"},["Shrike Island"],["Abandoned Prison","Solitary Confinement"]},"go to Arastas")})
    foreach(var order in orders)foreach(int mode in new[]{1,2}){
        string run=town+" "+string.Join(',',order)+" mode "+mode;
        var d=new Coach{Mode=mode};d.Enter(start);d.Enter(town);HashSet<int> finished=[];
        foreach(int t in order){
            foreach(string z in trips[t]){
                d.Enter(z);Check(d.Current.Zone==z,"enters "+z+" in "+run);
                if(z==trips[t][^1])continue;
                d.Enter(town);Check(d.Current.Zone==z,"town trip from "+z+" in "+run);d.Enter(z);
            }
            finished.Add(t);d.Enter(town);
            if(finished.Count==3 && town=="Kingsmarch"){
                // The bonus islands that were sailed past come before the end of the act.
                List<string> late=[];
                while(!d.Current.Action.Contains(then) && late.Count<20){string z=d.Current.Zone;late.Add(z);Check(d.Away,"on the way to "+z);d.Enter(z);Check(!d.Away,"reaches "+z);d.Enter(town);if(Coach.Handin(d.Current) && !d.Away)d.Finish();}
                Check(late.Distinct().SequenceEqual(["Kedge Bay","Journey's End","Isle of Kin","Volcanic Warrens","Eye of Hinekora","Halls of the Dead","Trial of the Ancestors","Plunder's Point"]),"missed islands in "+run+": "+string.Join(',',late));
            }
            if(finished.Count==3){Check(d.Current.Action.Contains(then) && !d.Away,"all parts in "+run);break;}
            int next=Array.FindIndex(trips,x=>x.Contains(d.Current.Zone));
            Check(next>=0 && !finished.Contains(next),"next open trip in "+run);
            Check(!finished.Any(f=>trips[f].Any(z=>Onward(d)=="Go to "+z)),"finished trip not offered in "+run);
            d.Enter(trips[t][^1]);Check(d.Current.Zone==trips[t][^1],"back to finish in "+run);d.Enter(town);
        }
    }
    // The story route with every optional area skipped, and the whole route, with a town trip after each area.
    foreach(bool all in new[]{false,true})foreach(bool trip in new[]{false,true}){
        var d=new Coach();string was="";
        foreach(var stop in d.Route().GroupBy(o=>o.Stop)){
            var o=stop.First();if(!all && Coach.Optional(o))continue;
            d.Enter(o.Zone);
            // Skipped bonus areas are still offered in town.
            if(!all && o.Zone==towns[o.Act-1] && Coach.Optional(d.Current) && d.Current.Stop!=o.Stop){Check(!d.P.Visited.Contains(d.Current.Stop),"bonus area offered in town");d.Jump(o.Id);}
            bool again=Coach.All.Count(x=>x.Zone==o.Zone && x.Mode<=1)!=stop.Count();
            Check(d.Current.Stop==o.Stop,$"stop {o.Stop} {o.Zone} after {was}, all {all}, trip {trip}, got {d.Current.Stop} {d.Current.Zone}");
            Check(d.Next(true).Length>8,"always a next step at "+o.Zone);was=o.Zone;
            if(!trip || again || o.Zone==towns[o.Act-1] || o.Act==6)continue;
            d.Enter(towns[o.Act-1]);Check(d.Current.Stop>=o.Stop-1 || !all && Coach.Optional(d.Current) && !d.P.Visited.Contains(d.Current.Stop),"town does not go back after "+o.Zone);
        }
    }
    Check(Coach.All.Where(o=>Coach.Optional(o) && o.Mode==1).All(o=>o.How.StartsWith("sail") || o.How.StartsWith("desert map") || Coach.All.Any(x=>x.Stop<o.Stop && o.How.Contains(x.Zone.Replace("The ","")))),"bonus areas say where they are");
    Check(Coach.Gates.Select(g=>Coach.All.First(o=>o.Stop==g).Zone).SequenceEqual(["Clearfell Encampment","The Ardura Caravan","Ziggurat Encampment","Kingsmarch","Noble Terraces"]) && Coach.All.First(o=>o.Stop==Coach.Gates[2]).Action.Contains("past"),"last stops of the acts");
    // A bonus area that was walked past comes back before the act ends.
    var miss=new Coach();foreach(string z in new[]{"Hunting Grounds","Ogham Farmlands","Ogham Village","The Manor Ramparts","Ogham Manor","Clearfell Encampment"})miss.Enter(z);
    Check(miss.Current.Zone=="Freythorn" && miss.Away && miss.Reward(miss.Current)=="+30 Spirit","missed Freythorn");Show(miss,"guide-missed");
    miss.Enter("Ogham Manor");Check(miss.Current.Zone=="Ogham Manor" && !miss.Away && miss.Rest().Any(o=>o.Action.Contains("Count Geonor")),"back to finish the last boss first");miss.Enter("Clearfell Encampment");
    miss.Enter("Hunting Grounds");Check(miss.Current.Zone=="Freythorn","on the way there");
    miss.Enter("Freythorn");Check(!miss.Away,"in Freythorn");miss.Enter("Clearfell Encampment");Check(miss.Current.Action.Contains("Finn"),"skull and Finn");
    miss.Finish();Check(miss.Current.Action.Contains("Beast's trail") && !miss.Away,"then the act ends");
    miss.Enter("Vastiri Outskirts");Check(miss.Current.Act==2 && !miss.Away,"next act");
    var walk=new Coach();foreach(string z in new[]{"Ogham Manor","Clearfell Encampment"})walk.Enter(z);Check(walk.Current.Action.Contains("Beast's trail"),"a late start is not sent back");
    var den=new Coach();foreach(string z in new[]{"The Hallowed Tombs","Gardens of Cecilia","Fallen Estates","Den of Pleasure","Estate of the High Templar","The Undercroft","Cradle of the Nine","The Procession Hall","Noble Terraces"})den.Enter(z);
    Check(Onward(den)=="Go to Blighted Crypt" || den.Next()=="Go to Blighted Crypt","missed crypt before the last boss");den.Enter("Blighted Crypt");Check(den.Ahead()!.Zone=="Square of the Saviour","then the last boss");
    // The bonus area comes before the gate out, and walking past it is said at once.
    var first=new Coach();foreach(string z in new[]{"The Hallowed Tombs","Blighted Crypt","Gardens of Cecilia","Fallen Estates"})first.Enter(z);
    Check(first.First?.Zone=="Den of Pleasure" && first.Forgot()==null,"the den before the gate");Show(first,"guide-den1");
    first.Enter("Estate of the High Templar");Check(first.Forgot()?.Zone=="Den of Pleasure" && first.Near(first.Forgot()!)=="Fallen Estates → Den of Pleasure" && first.Current.Zone=="Estate of the High Templar","told at once");Show(first,"guide-den2");
    first.Enter("Fallen Estates");Check(first.First?.Zone=="Den of Pleasure","back at the den");first.Enter("Den of Pleasure");first.Enter("Fallen Estates");Check(first.First==null && !first.Away && first.Ahead()!.Zone=="Estate of the High Templar","then the gate");Show(first,"guide-den3");
    first.Enter("Estate of the High Templar");Check(first.Forgot()==null,"nothing forgotten");
    var city=new Coach();city.Enter("The Matlan Waterways");city.Enter("The Azak Bog");city.Enter("Ziggurat Encampment");city.Enter("The Drowned City");Check(city.First?.Zone=="The Molten Vault","the vault before the stairway");Show(city,"guide-city");
    city.Enter("Apex of Filth");Check(city.Forgot()?.Zone=="The Molten Vault","vault walked past");
    var late0=new Coach();late0.Enter("Apex of Filth");Check(late0.Forgot()==null,"a late start is not sent back");
    var first0=new Coach();foreach(string z in new[]{"Gardens of Cecilia","Fallen Estates"})first0.Enter(z);var city0=new Coach();foreach(string z in new[]{"The Azak Bog","Ziggurat Encampment","The Drowned City"})city0.Enter(z);
    foreach(var o in Coach.All.Where(o=>Coach.Optional(o) && o.Mode==1 && o.Act!=4)){var x=new Coach();Row("Go to "+x.Near(o),15,true,Room(x.Reward(o)));}
    foreach(var q in new[]{first0,city0})Row(q.Here(q.Current.Lines[^1])+" → go to "+q.Beyond!.Zone,13,false,Room(""));
    Check(first0.Beyond!.Zone=="Estate of the High Templar" && city0.Beyond!.Zone=="Apex of Filth","both exits are named");
    Check(Renderer.Parts("Go to Fallen Estates → Den of Pleasure").Count(p=>p.Area)==2 && Renderer.Parts("Go to town → see Una").Count(p=>p.Area)==1 && Renderer.Parts("Talk to Una in the Hunting Grounds").All(p=>!p.Area),"only places to go to get a door");
    foreach(var o in Coach.All.Where(o=>!o.How.StartsWith("-")))Check(Renderer.Parts("Go to "+o.Zone).Count(p=>p.Area)==1,"door for "+o.Zone);
    Check(wide.Count==0,"way back too long\n"+string.Join('\n',wide.Distinct()));
    var back=new Coach();foreach(string z in new[]{"The Hallowed Tombs","Blighted Crypt","Gardens of Cecilia","Fallen Estates","Estate of the High Templar","The Undercroft","Cradle of the Nine","The Procession Hall","Noble Terraces"})back.Enter(z);
    Check(back.Leave(back.Ahead()!)=="Go to Fallen Estates → Den of Pleasure" && back.Behind(back.Ahead()!) && back.Reward(back.Ahead()!)=="+2 passive pts","going back says why");Row(back.Leave(back.Ahead()!),13,false,Room("+2 passive pts"));Show(back,"guide-back5");
    back.Enter("Fallen Estates");Check(back.Away && back.Current.Zone=="Den of Pleasure","on the way to the den");Show(back,"guide-back5b");
    back.Enter("Den of Pleasure");back.Enter("Fallen Estates");Check(back.First==null && back.Forgot()==null && back.Ahead()!.Zone=="Square of the Saviour","not back to the den");back.Enter("Den of Pleasure");Check(back.Leave(back.Ahead()!).StartsWith("Go to Square of the Saviour"),"then the last boss again");
    Check(!new Coach().Route().Any(o=>o.Zone=="Temple of Chaos") && Coach.Rewards(3).Any(o=>o.Zone=="Temple of Chaos"),"temple is off the route and stays in the bonus list");
    var parked=Path.Combine(output,"wake.json");var wake=new Coach();int id=Coach.All.Single(o=>o.Mode>2).Id;wake.P.Cursor=id;wake.Save(parked);
    Check(Coach.Load(parked).Current.Zone=="The Dreadnought","save parked on a removed step");
    var temple=new Coach();temple.Enter("Chimeral Wetlands");Show(temple,"guide-wetlands");
    Check(temple.Next(true)=="Go to Jiquani's Machinarium: green door behind the boss arena","the way to the Machinarium");
    temple=new Coach{Mode=2};temple.Enter("Trial of Chaos");Check(temple.Current.Zone=="Temple of Chaos" && !temple.Away,"both names of the temple");
    var waters=new Coach();waters.Enter("The Matlan Waterways");waters.Enter("Ziggurat Encampment");Check(waters.Current.Zone=="The Azak Bog","the bog is next, also from town");Show(waters,"guide-bog");waters.Enter("The Azak Bog");waters.Enter("Ziggurat Encampment");Check(waters.Current.Lines[0].Contains("red wheel") && waters.Current.Lines[1].Contains("talk to Alva") && waters.Next(true).Contains("next to Alva"),"the water has to go before the city");Show(waters,"guide-water");waters.Enter("The Drowned City");Check(!waters.Away,"the bog can be skipped");
    var dry=new Coach();foreach(string z in new[]{"Jungle Ruins","The Matlan Waterways"})dry.Enter(z);dry.Finish();
    dry.Enter("The Azak Bog");dry.Finish();dry.Enter("Ziggurat Encampment");dry.Enter("The Matlan Waterways");
    Check(!dry.Away && dry.Current.Action.Contains("red wheel"),"a ticked area still says what to do there");Show(dry,"guide-ticked-area");
    dry.Enter("Ziggurat Encampment");Check(dry.Current.Lines[1].Contains("talk to Alva") && dry.Next(true).Contains("The Drowned City"),"then back to town");
    var eye=new Coach();eye.Enter("Eye of Hinekora");Check(eye.Exit(eye.Ahead()!)=="Halls of the Dead: down the stairs by the last checkpoint","the way out does not repeat this area");Check(eye.Shown().Count==1 && eye.Current.Lines[0].Contains("Kaom") && eye.Current.Lines[1].Contains("coffin"),"tests first, then the coffin");Show(eye,"guide-eye");var halls4=new Coach();halls4.Enter("Halls of the Dead");Show(halls4,"guide-halls");
    eye.Enter("Kingsmarch");Check(eye.How(Coach.All.First(o=>o.Zone=="Halls of the Dead")).StartsWith("in the Eye of Hinekora"),"from town it names the area");
    var refuge=new Coach();refuge.Enter("Nexus of Nightmare");refuge.Enter("Ziggurat Refuge");Check(!refuge.Paused && refuge.Current.Action.Contains("book from Doryani"),"last book at the refuge");
    var titan=new Coach();titan.Enter("The Ardura Caravan");titan.Enter("The Titan Grotto");titan.Enter("The Ardura Caravan");Show(titan,"guide-back");
    var road=new Coach();road.Enter("The Spires of Deshar");road.Enter("The Ardura Caravan");road.Finish();Show(road,"guide-how");
    var inn=new Coach();inn.Enter("Jungle Ruins");Show(inn,"guide-both");
});
Group("Passive points tick themselves",()=>{
    var file=Path.Combine(output,"points.txt");
    const string got="2026/12/31 09:17:52 1 a [INFO Client 1] : You have received 2 Passive Skill Points.\n2026/12/31 09:17:52 1 a [INFO Client 1] : You have received 2 Weapon Set Passive Skill Points.\n";
    static string Area(string s)=>$"2026/12/31 09:00:00 1 a [INFO Client 1] [SCENE] Set Source [{s}]\n";
    File.WriteAllText(file,Area("Hunting Grounds")+got);
    var log=new LogReader();Check(log.Tail(file,"Oak").Claims!.Length==0,"old lines are not claimed");
    File.AppendAllText(file,got);Check(log.Tail(file,"Oak").Claims!.SequenceEqual([""]),"one claim for both lines");
    File.AppendAllText(file,Area("Freythorn")+got+"2026/12/31 09:18:00 1 a [INFO Client 1] $Someone: You have received 2 Passive Skill Points.\n");
    Check(log.Tail(file,"Oak").Claims!.SequenceEqual(["Freythorn"]),"area of the claim, chat ignored");
    int Id(string zone)=>Coach.All.Single(o=>o.Zone==zone && o.Bonus=="+2 passive pts").Id;
    var d=new Coach();d.Enter("Hunting Grounds");d.Claim("Hunting Grounds");
    Check(d.P.Done.SetEquals([Id("Hunting Grounds")-1,Id("Hunting Grounds")]) && d.Current.Zone=="Freythorn","book used where it drops");
    d.Enter("Freythorn");d.Enter("Ogham Farmlands");d.Enter("Clearfell Encampment");d.Claim("Clearfell Encampment");
    Check(d.P.Done.Contains(Id("Ogham Farmlands")) && d.Current.Zone=="Ogham Village","lute handed in at town");
    int count=d.P.Done.Count;d.Claim("Clearfell Encampment");Check(d.P.Done.Count==count,"nothing left to claim");
    var skip=new Coach();skip.Enter("Hunting Grounds");skip.Enter("Freythorn");skip.Enter("Ogham Farmlands");skip.Enter("Clearfell Encampment");skip.Claim("Clearfell Encampment");
    Check(skip.P.Done.Contains(Id("Ogham Farmlands")) && !skip.P.Done.Contains(Id("Hunting Grounds")),"latest area first");
    var later=new Coach();later.Enter("Hunting Grounds");later.Enter("Freythorn");later.Claim("Freythorn");
    Check(later.P.Done.Contains(Id("Hunting Grounds")) && later.Current.Zone=="Freythorn","used in the next area");
});
Group("One press ticks the step",()=>{
    var d=new Coach();d.Enter("Clearfell");int first=d.Current.Id;
    Check(d.Finish() && d.P.Done.SetEquals([first]) && d.Current.Id==first+1,"ticks and moves on");
    Check(d.Finish() && d.P.Done.SetEquals([first,first+1]) && d.Away,"two quick presses tick two steps");
    Check(!d.Finish() && d.P.Done.Count==2,"nothing to tick while travelling");
    d.Toggle(first);Check(d.P.Done.SetEquals([first+1]),"undone in the checklist");
    d.Enter("Shoreline Hideout");Check(!d.Finish(),"not while the guide is hidden");
    d.Enabled=false;d.Enter("The Red Vale");Check(!d.Finish(),"not while the guide is off");
    var end=new Coach();end.Jump(Coach.All.Last(o=>o.Mode<=1).Id);
    Check(end.Finish() && !end.Finish(),"last step is not ticked twice");
    Check(MacKeys.Keys("Done?  Press F4")=="Done?  Press ⌘4","Mac key name");
    using var render=new Renderer();var show=new Coach();show.Enter("Clearfell");show.Finish();
    using var b=render.Strip(1.5f,show,false,"Running","F9");using var f=b.Encode(SKEncodedImageFormat.Png,100);
    File.WriteAllBytes(Path.Combine(output,"guide-ticked.png"),f.ToArray());
});
Group("Area names from the log",()=>{
    foreach(var (mode,zone) in new[]{(1,"Mud Burrow"),(0,"Hunting Grounds"),(0,"Keth")}){
        var d=new Coach{Mode=mode};d.Enter(zone);
        Check(!d.Paused && d.P.Cursor==0,"guide stays up in "+zone);
        d.Enter("Shoreline Hideout");Check(d.Paused,"hideout still pauses");
    }
    // A town trip halfway through an area must not use up the visit that follows it.
    var trip=new Coach();
    foreach(string zone in new[]{"The Riverbank","Clearfell Encampment","Clearfell","The Grelwood","Clearfell Encampment","The Grelwood","The Red Vale","Clearfell Encampment"})trip.Enter(zone);
    Check(trip.Current.Action.Contains("runed spikes"),"first return to town");
    trip.Enter("The Red Vale");Check(trip.Current.Zone=="The Red Vale","back to finish the area");
    trip.Enter("Clearfell Encampment");Check(trip.Current.Action.Contains("runed spikes"),"second return to town");
    trip.Enter("The Grelwood");Check(trip.Current.Action.Contains("place the spikes"),"on to the tree");
    // The two tombs can be done in either order.
    foreach(var tombs in new[]{new[]{"Mausoleum of the Praetor","Tomb of the Consort"},["Tomb of the Consort","Mausoleum of the Praetor"]}){
        var keys=new Coach();keys.Enter("The Grim Tangle");keys.Enter("Cemetery of the Eternals");
        Check(keys.Current.Action.Contains("any order"),"both tombs named first");
        Check(keys.Next()=="Go to either tomb","next names both");
        keys.Enter(tombs[0]);Check(keys.Current.Zone==tombs[0] && Onward(keys)=="Go to "+tombs[1],"first tomb");
        keys.Enter("Cemetery of the Eternals");Check(keys.Current.Zone==tombs[1],"other tomb is not forgotten");
        keys.Enter("Clearfell Encampment");Check(keys.Current.Zone==tombs[1],"town trip between tombs");
        keys.Enter(tombs[1]);keys.Enter("Cemetery of the Eternals");
        Check(keys.Current.Action.Contains("both key pieces"),"gate after both tombs");
    }
    var ticks=new Coach();ticks.Enter("The Grim Tangle");ticks.Enter("Cemetery of the Eternals");ticks.Enter("Tomb of the Consort");
    ticks.Finish();Check(ticks.Current.Zone=="Mausoleum of the Praetor","ticking keeps the other tomb");
    var dream=new Coach();dream.Enter("Corrupted Expanse");
    foreach(var (zone,then) in new[]{("Tavakai's Dream","Asala's Dream"),("Asala's Dream","Doryani's Dream"),("Doryani's Dream","Corrupted Expanse")}){
        dream.Enter(zone);dream.Enter("Corrupted Expanse");Check(dream.Current.Zone==then,"after "+zone);
    }
    // Walk every route with a town trip and a return in each area.
    string[] towns=["Clearfell Encampment","The Ardura Caravan","Ziggurat Encampment","Kingsmarch","The Hideaway","All That Remains"];
    foreach(int mode in Enumerable.Range(0,3)){
        var tour=new Coach{Mode=mode};List<string> lost=[];
        foreach(var stop in tour.Route().GroupBy(o=>o.Stop)){
            var at=stop.First();tour.Enter(at.Zone);
            if(tour.Current.Stop!=at.Stop){lost.Add($"enter {at.Stop} {at.Zone} -> {tour.Current.Stop} {tour.Current.Zone}");tour.Jump(at.Id);}
            string town=towns[at.Act-1];
            if(at.Stop==0||Coach.Norm(at.Zone)==Coach.Norm(town))continue;
            for(int n=0;n<2;n++){
                tour.Enter(town);tour.Enter("Shoreline Hideout");tour.Enter(at.Zone);
                if(tour.Current.Stop!=at.Stop){lost.Add($"return {at.Stop} {at.Zone} -> {tour.Current.Stop} {tour.Current.Zone}");tour.Jump(at.Id);}
            }
        }
        Check(lost.Count==0,$"mode {mode} lost its place\n"+string.Join('\n',lost));
    }
    var alias=new Coach{Mode=2};alias.Enter("Root Hollow");
    Check(alias.Current.Zone=="The Grim Tangle" && Coach.Norm(alias.Zone)==Coach.Norm(alias.Current.Zone),"Root Hollow belongs to its stop");
    alias.Jump(3);alias.Enter("Root Hollow");Check(alias.P.Cursor==3,"repeated area keeps the chosen step");
    var file=Path.Combine(output,"areas.txt");
    const string start="[INFO Client 2] [SCENE] Set Source [Clearfell]\n";
    foreach(string line in new[]{"[DEBUG Client 2] Generating level 65 area \"HideoutShoreline\" with seed 1\n","[INFO Client 2] [SCENE] Set Source [Act 6]\n"}){
        File.WriteAllText(file,start+line);
        Check(new LogReader().Tail(file,"Oak").Zone=="Clearfell","not an area: "+line);
    }
});
Group("Quest hints name the current step",()=>{
    foreach(var step in Coach.All){
        var d=new Coach{Hints=true,Mode=2};d.Enter(step.Zone);d.Jump(step.Id);
        d.Observe(["Someone defeated","Quest complete","Quest finished","Reward claimed","Someone slain"]);
        Check(d.Hint=="","generic message on step "+step.Id);
    }
    var clear=new Coach{Hints=true};clear.Enter("Clearfell");
    clear.Observe(["Rust King defeated"]);Check(clear.Hint=="","another boss");
    clear.Observe(["Beira defeated"]);Check(clear.Hint!="","the right boss");
    foreach(var (zone,boss) in new[]{("The Red Vale","Rust King"),("The Spires of Deshar","Tor Gul"),("Oriath Harbour","Odyg"),("Estate of the High Templar","Siro"),("The Procession Hall","Nero")}){
        var d=new Coach{Hints=true,Mode=2};var step=Coach.All.Single(o=>o.Zone==zone && o.Action.Contains(boss));
        d.Enter(zone);d.Jump(step.Id);
        d.Observe(["Neronian Guard defeated","Draven slain"]);Check(d.Hint=="","not "+boss);
        d.Observe([boss+" defeated"]);Check(d.Hint!="","short name "+boss);
    }
    var mists=new Coach{Hints=true};mists.Enter("Freythorn");mists.Jump(Coach.All.Single(o=>o.Action.Contains("King in the Mists")).Id);
    mists.Observe(["Rust King defeated"]);Check(mists.Hint=="","another king");
    mists.Observe(["The King in the Mists defeated"]);Check(mists.Hint!="","King in the Mists");
});
Group("Price rounding, missing rates and client version",()=>{
    var q=known with{DivineRate=null,ExaltedRate=.05m};
    foreach(var (amount,label) in new[]{(999.4m,"999"),(999.6m,"1k"),(1000m,"1k"),(999949m,"999.9k"),(999960m,"1m"),(1000000m,"1m")})
        Check(Renderer.FormatPrice(amount,q,false).label==label,"label "+amount);
    using var ui=new Renderer{Mode=CurrencyMode.Divine};
    Check(ui.Arrange(new Result(1920,1080,"test",[new Hit(new(300,300,150,16),SourceKind.Title,"x",q,null)]),at).Single().Label=="—","no unit after a missing price");
    var api=new SimulatedNetwork();
    using var m=new Market(folder+"-agent","Standard",api);m.Refresh(default).GetAwaiter().GetResult();
    Check(api.Agent.StartsWith("ExileAssist-F9/"+typeof(SimulatedNetwork).Assembly.GetName().Version!.ToString(3)+" "),"running version sent");
    const string setting="EXILEASSIST_PUBLIC_CONTACT";
    var contact=Environment.GetEnvironmentVariable(setting);
    try{Environment.SetEnvironmentVariable(setting,"abc@example.org\n");using var safe=new Market(folder+"-contact","Standard",new SimulatedNetwork());Check(safe.Snapshot.Count==0,"contact with a line break ignored");}
    finally{Environment.SetEnvironmentVariable(setting,contact);}
    using var slow=new Market(folder+"-slow","Standard",new SimulatedNetwork{Busy=true,Wait=TimeSpan.FromDays(4000)});
    slow.Refresh(default).GetAwaiter().GetResult();
    Check(slow.RetryAfter>DateTimeOffset.UtcNow.AddHours(23) && slow.RetryAfter<=DateTimeOffset.UtcNow.AddHours(24),"retry wait is at most a day");
    ui.Mode=CurrencyMode.Auto;
    float Tall(DateTimeOffset when)=>ui.Arrange(new Result(1920,1080,"test",[new Hit(new(300,300,54,54),SourceKind.Cell,"Greater x",known with{At=when,Feed="Currency"},null)]),at).Single().Bounds.H;
    Check(Tall(at)==Tall(at.AddHours(-3)),"older unit price keeps its size");
});
Group("First pin after a focus change and closest pin",()=>{
    const int w=1920,h=1080;
    var pixels=new byte[w*h*4];var random=new Random(4);
    for(int n=0;n<60;n++){
        int x=random.Next(w/8,w*7/8),y=random.Next(h/5,h*4/5);bool flat=n%2==0;
        for(int k=0;k<60;k++)for(int t=0;t<2;t++){
            int i=((y+(flat?t:k))*w+x+(flat?k:t))*4;
            pixels[i]=180;pixels[i+1]=130;pixels[i+2]=140;
        }
    }
    var map=new MapMemory(w,h);map.Suspend();map.Update(pixels);
    Check(map.Add(800,500,pixels)=="","first pin after a pause");
    int r=MapPin.Radius(h);
    Check(map.Add(802+r,500,pixels)=="" && map.Add(800+r,500,pixels)=="Chaos","close pins");
    Check(map.Tier(0)==CurrencyMode.Exalted && map.Tier(1)==CurrencyMode.Chaos,"closest pin changes colour");
    Check(map.Add(800,501+r,pixels)=="" && map.Count==3,"outside the reach is a new pin");
});
if(Environment.GetEnvironmentVariable("HIDEOUT") is string hideout)Group("Map points without icons",()=>{
    var pic=Frame.Load(hideout);
    int w=pic.W,h=pic.H;
    var map=new MapMemory(w,h);
    var data=new byte[w*h*4];
    // Keep only violet strokes in the moving overlay. Terrain scrolls independently.
    int[] px=[258,335],py=[389,473];
    int failures=0;
    for(int t=0;t<=60;t++){
        int d=Math.Min(t,60-t),dx=-15*d,dy=-4*d;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int u=x-dx,v=y-dy,k=(y*w+x)*4;
            int ground=((y+11*d)%h*w+(x+52*d)%w)*4;
            int p=(v*w+u)*4;
            var a=pic.Pixels;
            bool line=u<w&&v<h&&u<990&&v>230&&v<600&&a[p]>88&&a[p]>a[p+2]+7&&a[p]>a[p+1]+9
              && Math.Abs(a[p+1]-a[p+2])<22 && u>105;
            for(int c=0;c<3;c++)data[k+c]=line?a[p+c]:(byte)Math.Min(148,a[ground+1]*(c==0?.61:c==1?.81:.96));
        }
        map.Update(data);
        for(int i=0;i<2;i++){
            if(t==0)Check(map.Add(px[i],py[i],data)=="","pin bare ground");
            var at=map.At(i);
            if(px[i]+dx>25 && (!at.Visible||Math.Abs(at.X-px[i]-dx)>3||Math.Abs(at.Y-py[i]-dy)>3))failures++;
            if(px[i]+dx<0 && at.Visible)failures++;
        }
    }
    Check(failures==0,$"Incorrect or missing positions {failures}");
});
if(Environment.GetEnvironmentVariable("PIN_IMAGE") is string filePath)Group("F10 pin on real map crops",()=>{
    var src=Frame.Load(filePath);
    int side=MapPin.Half(src.H)*2+1;
    byte[] Crop(int x,int y){
        byte[] data=new byte[side*side*4];
        for(int i=0;i<side;i++)Buffer.BlockCopy(src.Pixels,((y+i)*src.W+x)*4,data,i*side*4,side*4);
        return data;
    }
    // Pan a viewport over the supplied map. All six towers leave together.
    (int X,int Y)[] targets=[(741,515),(753,185),(883,271),(834,470),(957,662),(978,129)];
    foreach(int height in new[]{750,1040}){
        int width=1080;
        var map=new MapMemory(width,height);
        var frame=new byte[width*height*4];
        void Pan(int left,int noise=0){
            Array.Clear(frame);
            for(int j=0;j<Math.Min(height,src.H);j++){
                int start=Math.Max(0,-left),end=Math.Min(width,src.W-left);
                if(end>start)Buffer.BlockCopy(src.Pixels,((j*src.W)+left+start)*4,frame,(j*width+start)*4,(end-start)*4);
            }
            if(noise!=0)for(int j=0;j<frame.Length;j+=4){
                int shade=((j/4+noise)%19)-9;
                for(int z=0;z<3;z++)frame[j+z]=(byte)Math.Clamp(frame[j+z]+shade,0,255);
            }
            map.Update(frame);
        }
        Pan(320);
        foreach(var pt in targets)Check(map.Add(pt.X-320,pt.Y,frame)=="","pin initial");
        int allGone=0;var timer=Stopwatch.StartNew();
        for(int f=1;f<=100;f++){
            int left=320+Math.Min(f,100-f)*16;
            Pan(left);
            if(left>=1000){
                Check(map.Visible==0,"all off screen "+f+" "+map.Visible);allGone++;
            }
            if(left<=650||left>=1000)Check(map.Located,"map position "+height+" "+f+" "+left);
            for(int i=0;i<6;i++){
                var p=map.At(i);var q=targets[i];int ex=q.X-left;
                if(ex>40)Check(p.Visible && Math.Abs(p.X-ex)<=2 && Math.Abs(p.Y-q.Y)<=2,$"wrong pin h={height} f={f} i={i} {p} want {ex} {q.Y}");
            }
        }
        Console.WriteLine($"Return test {height}px, {allGone} empty frames, {timer.ElapsedMilliseconds} ms");
        Array.Clear(frame);for(int j=0;j<7;j++)map.Update(frame);
        Check(map.Visible==0 && map.Count==6,"occluded map hides and retains");
        map.Suspend();Check(map.Count==6 && map.Visible==0,"pause all pins");
        for(int j=0;j<6;j++)Pan(410,j+1);
        for(int i=0;i<6;i++)Check(map.At(i).Visible && Math.Abs(map.At(i).X-targets[i].X+410)<=2,"return after loss "+i);
    }
    var pins=new MapMemory(src.W,src.H);pins.Update(src.Pixels);
    for(int n=0;n<24;n++)Check(pins.Add(140+n*55,300,src.Pixels)==""&&pins.Tier(n)==CurrencyMode.Exalted,"add blue "+n);
    Check(pins.Add(690,300,src.Pixels)=="Chaos"&&pins.Add(690,300,src.Pixels)=="Divine","orange pin");
    pins.Add(140,300,src.Pixels);pins.Suspend();pins.Update(src.Pixels);
    Check(pins.Visible==24&&pins.Tier(0)==CurrencyMode.Chaos&&pins.Tier(10)==CurrencyMode.Divine,"retain colours");
    Check(pins.Add(690,300,src.Pixels)=="Exalted"&&pins.Count==24,"cycle without duplicate");
    var target=pins.At(6);
    var shown=Enumerable.Range(0,pins.Count).Select(i=>new MapMemory.Marker(pins.Number(i),pins.At(i).X,pins.At(i).Y)).ToArray();
    Check(MapMemory.Pick(shown,target.X,target.Y,src.H)==7,"centre points to #7");
    Check(MapMemory.Pick(shown,target.X+7,target.Y-8,src.H)==7,"badge points to #7");
    Check(MapMemory.Pick(shown,0,0,src.H)==0&&!pins.Remove(0)&&pins.Count==24,"miss leaves markers alone");
    pins.Add(690,300,src.Pixels);pins.Add(690,300,src.Pixels);
    Check(pins.Remove(7)&&!pins.Remove(7)&&pins.Count==23,"delete middle only");
    pins.Suspend();pins.Update(src.Pixels);
    Check(pins.Number(6)==8&&pins.Number(9)==11&&pins.Tier(9)==CurrencyMode.Divine&&pins.Tier(0)==CurrencyMode.Chaos,"keep IDs and colours after resume");
    Check(pins.Add(470,300,src.Pixels)==""&&pins.Number(23)==25,"new pin has unique number");
    foreach(var pin in shown)pins.Remove(pin.Number);
    Check(pins.Count==1&&pins.Remove(25)&&pins.Visible==0&&pins.Count==0,"delete last");
    var all=new Towers();
    (int X,int Y)[] loc=[(1009,234),(1025,276),(1050,202),(883,271),(1301,148),(834,470)];
    foreach(var (x,y) in loc){
        int ox=x-side/2,oy=y-side/2;
        Check(all.Add(x,y,()=>new MapPin(x,y,src.H,Crop(ox,oy),side,ox,oy))=="","add tower");
    }
    Check(all.Count==6 && all.Visible==6,"six towers");

    Check(all.Add(1301,148,()=>throw new Exception())=="Top tower" && all.At(0).X==1301 && all.Count==6,"promote existing");
    var ordered=Enumerable.Range(0,6).Select(i=>all.At(i)).ToArray();
    for(int f=1;f<=72;f++){
        int dx=(int)(55*Math.Sin(f*.24)),dy=(int)(36*Math.Sin(f*.3));
        bool blank=f>=15&&f<33;
        all.Track((pin,guide)=>{
            int l=Math.Clamp(pin.X-side/2,dx,src.W-side+dx),t=Math.Clamp(pin.Y-side/2,dy,src.H-side+dy);
            var data=Crop(l-dx,t-dy);
            if(blank && pin.X>1200)Array.Clear(data);
            return pin.Follow(data,side,l,t,guide);
        });
        for(int i=0;i<6;i++){
            var a=all.At(i);var orig=ordered[i];
            Check(a.X==orig.X+dx&&a.Y==orig.Y+dy&&a.Visible==(!blank||i!=0),$"group f={f} i={i} {a} expected {orig.X+dx},{orig.Y+dy}");
        }
    }
    all.Clear();Check(all.Count==0 && all.Visible==0,"F11 reset");
    using var ui=new Renderer();
    var none=new Result(1280,720,"Test",[],"No clear match. Hover an item and scan again.");
    Check(ui.ScanStatus(none,DateTimeOffset.Now)=="No match","single status");
    using(var empty=ui.Live(none,null,DateTimeOffset.Now))Check(empty.Pixels.All(p=>p.Alpha==0),"no toast");
    using(var strip=ui.Strip(1.25f,new Coach(),true,"No match","F9"))
    using(var png=strip.Encode(SKEncodedImageFormat.Png,100)) File.WriteAllBytes(Path.Combine(output,"top6.png"),png.ToArray());
    for(int rank=1;rank<=6;rank++){
        using var sprite=ui.TowerBadge(1080,rank);
        Check(sprite.GetPixel(sprite.Width/2,sprite.Height/2).Alpha==0,"open centre");
        using var png=sprite.Encode(SKEncodedImageFormat.Png,100);File.WriteAllBytes(Path.Combine(output,$"tower{rank}.png"),png.ToArray());
    }
    var clock=Stopwatch.StartNew();int count=0;
    foreach(var (x,y) in new[]{(978,129),(1009,234),(1025,276),(1050,202),(883,271),(1301,148),(834,470),(1094,679),(741,515),(957,662),(752,185),(1167,235)}){
        var first=Crop(x-side/2,y-side/2);
        var pin=new MapPin(x,y,src.H,first,side,x-side/2,y-side/2);
        Check(pin.Valid,"lock "+x);
        int a=x,b=y;
        for(int i=0;i<48;i++){
            int u=pin.X-side/2,v=pin.Y-side/2;
            a+=(int)(20*Math.Cos(i*.42));b+=(int)(13*Math.Sin(i*.58));
            var raw=Crop(x-a+u,y-b+v);
            for(int j=0;j<raw.Length;j+=4){
                int z=(i+j/4)%21-10;
                for(int k=0;k<3;k++)raw[j+k]=(byte)Math.Clamp(raw[j+k]+z,0,255);
            }
            bool found=pin.Follow(raw,side,u,v);
            Check(found && pin.X==a&&pin.Y==b,$"tracking {x} frame {i} found {found} got {pin.X} {pin.Y} expected {a} {b}");count++;
        }
        for(int n=0;n<3;n++)Check(!pin.Follow(new byte[first.Length],side,pin.X-side/2,pin.Y-side/2),"hide on loss");
        Check(!pin.Follow(first,side,pin.X-side/2,pin.Y-side/2),"stay lost");
    }
    // The two adjacent silver-blue map emblems near the top of this screenshot.
    {
        int x=975,y=80,l=x-side/2;
        byte[] raw=Crop(l,0);
        var pair=new MapPin(x,y,src.H,raw,side,l,0);
        Check(pair.Valid,"pair lock");
        Check(pair.Follow(Crop(l+17,19),side,l,0)&&pair.X==x-17&&pair.Y==y-19,"retain correct icon when twin moves in");
        var gone=Crop(l+17,19);
        for(int j=-16;j<=16;j++)Array.Clear(gone,((pair.Y+j)*side+pair.X-l-16)*4,33*4);
        Check(!pair.Follow(gone,side,l,0),"hide when original leaves instead of jumping to twin");
        Check(pair.Follow(Crop(l+19,20),side,l,0)&&pair.X==x-19&&pair.Y==y-20,"return from brief obstruction");
    }
    Check(!new MapPin(200,200,src.H,new byte[side*side*4],side,90,90).Valid,"reject blank");
    Console.WriteLine($"Map replay {count} translations in {clock.ElapsedMilliseconds} ms incl. copies and lighting changes");
});
Console.WriteLine($"PASS {checks} checks. Windows input and desktop composition require a Windows PC.");
return;
sealed class SimulatedNetwork : HttpMessageHandler
{
    public int Hits,High,Tags;
    int running;
    public bool Fail,Busy;
    public string Agent="";
    public TimeSpan Wait=TimeSpan.FromMinutes(10);
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
    {
        Interlocked.Increment(ref Hits);Agent=request.Headers.UserAgent.ToString();
        if(request.Headers.Contains("If-None-Match"))Interlocked.Increment(ref Tags);
        int active=Interlocked.Increment(ref running);
        lock(this)High=Math.Max(High,active);
        try
        {
            await Task.Delay(2,token);
            if(Fail)throw new HttpRequestException("test offline");
            var res=new HttpResponseMessage(Busy?System.Net.HttpStatusCode.TooManyRequests:System.Net.HttpStatusCode.NotModified);
            if(Busy)res.Headers.RetryAfter=new System.Net.Http.Headers.RetryConditionHeaderValue(Wait);
            return res;
        }
        finally{Interlocked.Decrement(ref running);}
    }
}
