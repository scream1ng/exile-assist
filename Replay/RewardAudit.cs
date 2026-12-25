using ExileAssist;
using SkiaSharp;

// Real OCR over generated images. The oracle is independent of the OCR parser.
static class RewardAudit
{
    record Case(int Number,int Symbols,int Count,string Id,string Text);
    public static int Run(string[] args)
    {
        var path=args[1];
        Directory.CreateDirectory(path);
        using var market=new Market(Path.Combine(path,Guid.NewGuid().ToString("N")),Feeds.DefaultLeague);
        var book=market.Snapshot;
        var time=book.Items.Max(q=>q.At);
        var rows=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"Rewards.tsv")).Select((s,i)=>{
            var p=s.Split('\t');
            return new Case(i+1,int.Parse(p[0]),int.Parse(p[1]),p[2],p[3]);
        }).ToArray();
        if(rows.Length!=366)throw new Exception("Incomplete fixture");
        int height=args.Length>2?int.Parse(args[2]):1080;
        bool full=args.Contains("--full");
        float scale=height/1080f;
        string[] results=new string[rows.Length];
        int runeRows=0;
        var runeErrors=new System.Collections.Concurrent.ConcurrentBag<string>();
        var icons=new IconIndex();
        Parallel.ForEach(rows.Chunk(8),new ParallelOptions{MaxDegreeOfParallelism=5},()=>{
            return new Ocr();
        },(page,state,engine)=>{
            using var data=typeof(Book).Assembly.GetManifestResourceStream("Inter_400Regular.ttf");
            using var face=Environment.GetEnvironmentVariable("QA_FONT") is string file?
                SKTypeface.FromFile(file):SKTypeface.FromStream(data!);
            using var font=new SKFont(face,22);
            using var paint=new SKPaint{IsAntialias=true};
            using var bitmap=new SKBitmap((int)(950*scale),height,SKColorType.Bgra8888,SKAlphaType.Opaque);
            using var c=new SKCanvas(bitmap);
            c.Clear(SKColor.Parse("#584A38"));
            c.Scale(scale);
            int y=60;
            List<(Case row,float mid)> expected=[];
            foreach(var row in page)
            {
                bool tall=48+row.Symbols*54+font.MeasureText(row.Text)>688;
                int h=tall?98:52;
                paint.Color=SKColor.Parse("#D7C9AF");
                c.DrawRect(42,y,656,h,paint);
                for(int j=0;j<row.Symbols;j++){
                    int x=48+54*j;
                    if(j==row.Number%row.Symbols){
                        paint.Color=SKColor.Parse("#DDB24A");
                        c.DrawRect(x-3,y,52,52,paint);
                    }
                    paint.Color=SKColor.Parse("#594233");
                    c.DrawRect(x,y+3,46,46,paint);
                    paint.Color=SKColor.Parse("#F2DFBF");
                    c.DrawRect(x+2,y+5,42,42,paint);
                    paint.Color=SKColor.Parse("#513660");
                    c.DrawCircle(x+23,y+26,11,paint);
                }
                int mid=y+h-(tall?23:26);
                paint.Color=SKColor.Parse("#18130E");
                c.DrawText(row.Text,688,mid+8,SKTextAlign.Right,font,paint);
                expected.Add((row,mid*scale));
                y+=h+11;
            }
            c.Flush();
            var frame=new Frame(bitmap.Width,height,bitmap.Bytes);
            List<RuneRow> runes=[];
            var scan=full?Recognition.Scan(frame,book,engine,icons):
                new Result(frame.W,height,book.League,Rewards.Find(frame,book,engine,default,runes:runes));
            using var renderer=new Renderer();
            var badges=renderer.Arrange(scan,time).ToArray();
            var hits=scan.Hits.Where(x=>!x.Selected && x.Quote!=null).ToArray();
            foreach(var (r,mid) in expected){
                var found=hits.Where(x=>Math.Abs(x.Box.MidY-mid)<26*scale).ToArray();
                string status=found.Length==0?(r.Id=="-"?"skip":"miss"):
                    found.Length!=1 || found[0].Source!=SourceKind.Reward || found[0].Quote!.Id!=r.Id || found[0].Quantity!=r.Count?"wrong":
                    badges.Count(b=>b.Hit==found[0] && b.Amount>0 && b.Amount==found[0].Quote!.Chaos*r.Count && Math.Abs(b.Bounds.MidY-mid)<26*scale)==1?"pass":"badge";
                results[r.Number-1]=string.Join("\t",r.Number,r.Text,r.Id,r.Count,
                    string.Join(",",found.Select(x=>x.Quote!.Id)),string.Join(",",found.Select(x=>x.Quantity)),status);
            }
            if(!full)foreach(var (r,mid) in expected.Where(e=>e.row.Number<=324)){
                var found=runes.Where(x=>Math.Abs(x.Strip-mid)<26*scale).ToArray();
                Interlocked.Increment(ref runeRows);
                if(found.Length!=1 || found[0].Tiles[0].MidY>mid+8*scale || found[0].Tiles[0].MidY<mid-(48+r.Symbols*54+font.MeasureText(r.Text)>688?54:8)*scale || found[0].Runes.Length!=r.Symbols || found[0].Gold.Count(g=>g)!=1 || !found[0].Gold[r.Number%r.Symbols])
                    runeErrors.Add(r.Number+" "+r.Text+" "+(found.Length==1?string.Join("",found[0].Gold.Select(g=>g?1:0)):found.Length+" rows"));
            }
            if(hits.Any(x=>!expected.Any(e=>Math.Abs(x.Box.MidY-e.mid)<26*scale)))
                throw new Exception("Extra detection on page "+page[0].Number);
            return engine;
        },engine=>engine.Dispose());
        File.WriteAllLines(Path.Combine(path,"audit.tsv"),new[]{"Case\tLabel\tExpected\tQuantity\tDetected\tRead count\tStatus"}.Concat(results));
        var counts=results.GroupBy(s=>s.Split('\t').Last()).ToDictionary(g=>g.Key,g=>g.Count());
        Console.WriteLine(string.Join(", ",counts.Select(x=>$"{x.Key} {x.Value}")));
        if(!full)Console.WriteLine($"gold slots {runeRows-runeErrors.Count} of {runeRows}");
        foreach(var error in runeErrors.Order().Take(20))Console.WriteLine("  "+error);
        return runeErrors.IsEmpty && counts.GetValueOrDefault("pass")==265 && counts.GetValueOrDefault("skip")==101?0:1;
    }
}
