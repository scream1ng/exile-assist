using ExileAssist;
using SkiaSharp;
using System.Diagnostics;
using System.Text;
if(args.Length>=2 && args[0]=="--rewards")return RewardAudit.Run(args);
if(args.Length!=2){Console.Error.WriteLine("Replay <image folder> <test output folder>");return 1;}
var fixture=args[0];
var path=args[1];
Directory.CreateDirectory(path);
using var market=new Market(Path.Combine(path,"cache"),Feeds.DefaultLeague);
var book=market.Snapshot;
var icons=new IconIndex();
Console.WriteLine($"{book.Count} categories, {book.Items.Length} entries, {icons.Count} known icons at {book.Items.Max(q=>q.At)}");
using var engine=new Ocr();
using var renderer=new Renderer();
var watch=new Stopwatch();
foreach(string file in Directory.GetFiles(fixture).Where(x=>x.EndsWith(".png")||x.EndsWith(".webp")))
{
    var image=Frame.Load(file);
    if(Environment.GetEnvironmentVariable("QA_SCALES")=="1")
    {
        using var sk=SKBitmap.Decode(file);
        foreach(var hi in new[]{900,1080,1440,2160})
        {
            int wi=(int)Math.Round(sk.Width*(double)hi/sk.Height);
            using var scaled=new SKBitmap(wi,hi,SKColorType.Bgra8888,SKAlphaType.Opaque);
            using var canvas=new SKCanvas(scaled);
            canvas.DrawBitmap(sk,new SKRect(0,0,wi,hi));canvas.Flush();
            var sample=new Frame(wi,hi,scaled.Bytes);
            var result=Recognition.Scan(sample,book,engine,icons);
            Console.WriteLine($"QA {wi} {hi} => "+string.Join(", ",result.Hits.Where(v=>!v.Selected).Select(v=>v.Name+" "+v.Display(book.Items.Max(q=>q.At)))));
        }
    }
    string stem=Path.GetFileNameWithoutExtension(file);
    watch.Restart();
    var boxes=Cards.Locate(image);
    var scan=Recognition.Scan(image,book,engine,icons);
    Console.WriteLine($"{stem} {scan.Hits.Count} results in {watch.ElapsedMilliseconds} ms. {scan.Message}");
    foreach(var h in scan.Hits) Console.WriteLine($"  {h.Source} {h.Box.X:F1},{h.Box.Y:F1} {h.Box.W:F1}x{h.Box.H:F1}  {h.Name}  qty {h.Quantity?.ToString()??"?"}  {h.Display(book.Items.Max(q=>q.At))} {(h.Selected?"[selected]":"")}");
    if(Environment.GetEnvironmentVariable("QA_EXPECTED")=="1")
    {
        var final=scan.Hits.Where(h=>!h.Selected).ToArray();
        bool Has(string name,int? n=null)=>final.Any(h=>h.Quote?.Name==name && (n==null || h.Quantity==n));
        bool ok=stem switch{
            "rune"=>Has("Greater Resolve Rune",1) && Has("Orb of Alchemy",20) && Has("Vaal Orb",4) && Has("Regal Orb",19)
                    && Has("Exalted Orb",3) && Has("Exalted Orb",20) && Has("Orb of Augmentation",30)
                    && scan.Hits.Count(h=>h.Selected)==1 && final.Count(h=>h.Name=="Greater Resolve Rune")==1,
            "gem-reward" or "gem-hover"=>final.Length==8 &&
                final.Count(x=>x.Quote?.Id=="uncut-skill-gem-19")==1 &&
                (stem=="gem-hover" || final.Any(x=>x.Source==SourceKind.Reward && x.Quote?.Id=="uncut-skill-gem-19" && x.Quantity==1)) &&
                Has("Greater Orb of Augmentation",3) && final.Count(x=>x.Name.StartsWith("Warding Rune of ") && x.Quantity==1)==6 &&
                renderer.Arrange(scan,book.Items.Max(q=>q.At)).Any(b=>b.Hit.Quote?.Id=="uncut-skill-gem-19" && b.Amount>0),
            "gem-stash"=>final.Where(x=>x.Source==SourceKind.GemHeader).Select(x=>x.Quote?.Id)
                .SequenceEqual(new[]{"uncut-skill-gem-19","uncut-skill-gem-18","uncut-skill-gem-17","uncut-skill-gem-14","uncut-skill-gem-13","uncut-spirit-gem-13"}),
            "annulment"=>final.Count(h=>h.Source==SourceKind.Reward)==2 &&
                final.Where(h=>h.Source==SourceKind.Reward).OrderBy(h=>h.Box.Y)
                    .Select(h=>(h.Name,h.Quantity)).SequenceEqual(new (string,int?)[]{("Orb of Annulment",2),("Orb of Annulment",1)}),
            "bag"=>Has("Greater Desert Rune",1) && Has("Verisium",211) && Has("Divine Orb"),
            "exchange"=>Has("Simulacrum") && Has("Simulacrum Splinter") && scan.Hits.Count(h=>h.Source==SourceKind.Exchange && h.Quote!=null)>=26,
            "essences"=>final.Length==4 && final.All(h=>h.Quote?.Feed=="Essences"),
            "expedition"=>Has("Farrul's Rune of Grace",1) && Has("Farrul's Rune of the Hunt",1),
            _=>true
        };
        if(!ok)throw new Exception("Regression in "+stem);
        Console.WriteLine("PASS image "+stem);
    }
    if(Environment.GetEnvironmentVariable("RUNE_QA")=="1"){
        var runes=scan.Hits.Where(x=>x.Source==SourceKind.Reward).OrderBy(x=>x.Box.Y).ToArray();
        if(runes.Length!=4 || runes.Any(x=>x.Quantity!=1) || runes[0].Name!="Thane Girt's Rune of Wildness")throw new Exception("Rune quantity mismatch");
        Console.WriteLine("PASS four single runes");
    }
    if(Environment.GetEnvironmentVariable("REWARD_QA")=="1")
    {
        var expected=scan.Hits.Where(h=>h.Source==SourceKind.Reward).OrderBy(h=>h.Box.Y).ToArray();
        string[] ids=expected.Length==3?["Prismatic Alloy","Greater Orb of Transmutation","Greater Orb of Augmentation"]:
            ["Cyclonic Alloy","Orb of Alchemy","Glassblower's Bauble","Expansive Alloy","Glassblower's Bauble","Regal Orb","Exalted Orb"];
        int[] count=expected.Length==3?[1,3,3]:[1,3,3,1,2,3,2];
        if(expected.Length!=ids.Length || expected.Where((x,i)=>x.Quantity!=count[i] || x.Name!=ids[i]).Any())throw new Exception("Reward mismatch");
        foreach(var mode in Enum.GetValues<CurrencyMode>())
        {
            renderer.Mode=mode;
            var tags=renderer.Arrange(scan,book.Items.Max(q=>q.At)).Where(b=>b.Hit.Source==SourceKind.Reward).ToArray();
            if(tags.Length!=ids.Length || tags.Any(b=>b.Amount<=0 || b.Amount==null || b.Unit=="unknown"))throw new Exception("Badge mismatch");
        }
        renderer.Mode=CurrencyMode.Auto;
        Console.WriteLine("PASS rewards "+ids.Length);
    }
    if(stem=="gem-reward"){
        var visible=renderer.Arrange(scan,book.Items.Max(q=>q.At));
        if(scan.Info.Screen!="Runeshape" || visible.Count(x=>x.Best)!=1 ||
            visible.Single(x=>x.Best).Amount!=visible.Max(x=>x.Amount))throw new Exception("Top reward");
        renderer.LastScan=scan.Info;
        renderer.Diagnostics=true;
        using var menu=renderer.Menu(1.5f,book.League,"F9",new UpdateView("0.7.0 beta",UpdatePhase.Idle));
        using var preview=menu.Encode(SKEncodedImageFormat.Png,100);
        File.WriteAllBytes(Path.Combine(path,"diagnostics.png"),preview.ToArray());
        renderer.Diagnostics=false;
    }
    using var layer=renderer.Live(scan,icons,book.Items.Max(q=>q.At));
    Console.WriteLine($"Matched {scan.Hits.Count(h=>h.Source==SourceKind.Card)} of {boxes.Count} cards");
    using var source=SKBitmap.Decode(file);
    using var overlay=new SKCanvas(source);
    overlay.DrawBitmap(layer,0,0);overlay.Flush();
    if(boxes.Count>0 && scan.Hits.Any(z=>z.Source==SourceKind.Card) && Environment.GetEnvironmentVariable("QA_BOARD")=="1")
    {
        var origin=boxes[0];
        var cards=scan.Hits.Where(h=>h.Source==SourceKind.Card && h.Box.Y<origin.Y+origin.H*5.1f).ToList();
        int width=(int)(boxes.Max(b=>b.Right)-origin.X)+24;
        int height=(int)(cards.Max(c=>c.Box.Bottom)-origin.Y)+24;
        using var board=new SKBitmap(width,height);
        using var panel=new SKCanvas(board);panel.Clear(SKColor.Parse("#252728"));
        foreach(var card in cards)
        {
            var r=card.Box;
            panel.DrawBitmap(source,SKRect.Create(r.X,r.Y,r.W,r.H),SKRect.Create(12+r.X-origin.X,12+r.Y-origin.Y,r.W,r.H));
        }
        panel.Flush();
        using var pngBoard=board.Encode(SKEncodedImageFormat.Png,100);
        using var boardFile=File.Create(Path.Combine(path,stem+"-board.png"));pngBoard.SaveTo(boardFile);
    }
    var roi=stem switch{
        "gem-reward"=>SKRectI.Create(0,0,source.Width,source.Height),
        "gem-stash"=>SKRectI.Create(0,92,698,751),
        "rune"=>SKRectI.Create(1174,381,874,553),
        "essences"=>SKRectI.Create(265,158,600,174),
        "exchange"=>SKRectI.Create(274,96,910,678),
        "bag"=>SKRectI.Create(1090,252,800,620),
        "expedition"=>SKRectI.Create(230,157,856,337),
        _=>SKRectI.Create(0,0,source.Width,source.Height)
    };
    using var output=new SKBitmap();
    if(!source.ExtractSubset(output,roi))throw new InvalidOperationException("No overlap with output rectangle");
    using var stream=File.Create(Path.Combine(path,stem+".png"));
    using var png=output.Encode(SKEncodedImageFormat.Png,100);
    png.SaveTo(stream);
}
return 0;