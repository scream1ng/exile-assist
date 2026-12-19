using System.IO.Compression;
using System.Numerics;
using SkiaSharp;

namespace ExileAssist;

// Match a known square only after the interface edges support a grid.
// Normalized color samples ignore the top-left count. Never infer tiers from identical pictures.
public sealed partial class IconIndex
{
    const int Tiles=12;
    readonly Dictionary<string,byte[]> art=new();
    readonly Dictionary<string,float[]> vectors=new(),full=new();
    public int Count=>vectors.Count;
    const string Root="https://assets.poe.ninja/poe2/items/";
    static string FileKey(string url)=>url.StartsWith(Root,StringComparison.Ordinal)?url[Root.Length..].Replace('/','-'):"";
    public byte[]? Artwork(string url)=>art.GetValueOrDefault(FileKey(url));
    public IconIndex()
    {
        using var resource=typeof(IconIndex).Assembly.GetManifestResourceStream("Icons.zip");
        if(resource==null)return;
        using var zip=new ZipArchive(resource,ZipArchiveMode.Read);
        foreach(var file in zip.Entries)
        {
            using var stream=file.Open();
            byte[] encoded=new byte[file.Length];stream.ReadExactly(encoded);
            using var source=SKBitmap.Decode(encoded);
            if(source==null || source.Width!=source.Height)continue;
            using var canvas=new SKBitmap(source.Width,source.Height,SKColorType.Bgra8888,SKAlphaType.Premul);
            using(var g=new SKCanvas(canvas)){g.Clear(SKColors.Black);g.DrawBitmap(source,0,0);g.Flush();}
            var raw=canvas.Bytes;
            var feature=VectorOf(raw,canvas.Width,canvas.Height,new(0,0,canvas.Width,canvas.Height));
            var entire=VectorOf(raw,canvas.Width,canvas.Height,new(0,0,canvas.Width,canvas.Height),true);
            if(file.Name.StartsWith("uncut") && VectorOf(raw,canvas.Width,canvas.Height,new(0,0,canvas.Width,canvas.Height),true,true) is {} gvec)gemVectors[file.Name]=gvec;
            if(feature!=null && entire!=null){art[file.Name]=encoded;vectors[file.Name]=feature;full[file.Name]=entire;}
        }
    }

    static float[]? VectorOf(byte[] img,int w,int h,Area box,bool complete=false,bool gem=false)
    {
        if(box.X<0||box.Y<0||box.Right>w+.1f||box.Bottom>h+.1f)return null;
        var v=new float[Tiles*Tiles*3];
        Span<float> sum=stackalloc float[3];sum.Clear();
        int index=0;
        float step=box.W/(Tiles*3);
        for(int y=0;y<Tiles;y++)for(int x=0;x<Tiles;x++)
        {
            if(gem && y>=7)continue;
            if(!complete && y<4 && x<7)continue;
            int b=0,g=0,r=0;
            for(int a=0;a<3;a++)
            {
                int row=(int)(box.Y+step*(3*y+a));
                for(int c=0;c<3;c++)
                {
                    int i=(w*row+(int)(box.X+step*(3*x+c)))*4;
                    b+=img[i];g+=img[i+1];r+=img[i+2];
                }
            }
            v[index++]=b;v[index++]=g;v[index++]=r;
            sum[0]+=b;sum[1]+=g;sum[2]+=r;
        }
        for(int i=0;i<3;i++)sum[i]*=2.4f/index;
        float length=0;
        for(int i=0;i<index;i++)v[i]-=sum[i%3];
        if(complete && !gem)
        {
            // The liquid colours distinguish otherwise very similar exchange silhouettes.
            for(int i=0;i<index;i+=3)
            {
                float gray=(v[i]+v[i+1]+v[i+2])/3;
                for(int n=0;n<3;n++)v[i+n]+=(v[i+n]-gray)*1.6f;
            }
        }
        for(int i=0;i<index;i++)length+=v[i]*v[i];
        if(length<index*65*65)return null;
        float inv=1/MathF.Sqrt(length);
        for(int i=0;i<index;i++)v[i]*=inv;
        return v;
    }
    static float Score(float[] a,float[] b)
    {
        var acc=Vector<float>.Zero;int i=0;
        for(;i<=a.Length-Vector<float>.Count;i+=Vector<float>.Count)
            acc+=new Vector<float>(a,i)*new Vector<float>(b,i);
        float sum=Vector.Sum(acc);
        for(;i<a.Length;i++)sum+=a[i]*b[i];
        return sum;
    }
    static Area Inset(Area box,float scale)
    {
        float off=(1-scale)*box.W/2;
        return new(box.X+off,box.Y+off,box.W*scale,box.W*scale);
    }
    // The three tiers of these five orbs use the same base artwork.
    // Within a verified inventory cell, count long, neutral-white strokes in the bottom-right numeral.
    public static Quote? ReadTier(Frame f,Area cell,Quote[] family)
    {
        if(family.Length!=3 || !family.All(q=>q.Feed=="Currency"))return null;
        var basic=family.FirstOrDefault(q=>q.Id is "exalted" or "chaos" or "aug" or "regal" or "transmute");
        if(basic==null || cell.W<39 || cell.X<0 || cell.Y<0 || cell.Right>f.W || cell.Bottom>f.H)return null;
        int left=(int)Math.Round(cell.X+.615f*cell.W),right=(int)Math.Round(cell.X+.968f*cell.W);
        int top=(int)Math.Round(cell.Y+.66f*cell.H),bottom=(int)Math.Round(cell.Y+.97f*cell.H);
        int bright=0,dark=0;
        var stems=new List<int>();
        int last=-10;
        for(int x=left;x<right;x++)
        {
            int run=0,longest=0;
            for(int y=top;y<bottom;y++)
            {
                int i=(y*f.W+x)*4;
                int low=Math.Min(f.Pixels[i],Math.Min(f.Pixels[i+1],f.Pixels[i+2]));
                if(low>155){run++;bright++;longest=Math.Max(run,longest);}else run=0;
                if(f.Light(x,y)<30)dark++;
            }
            if(longest>=cell.W*.128f && longest<=cell.W*.254f)
            {
                if(x>last+1)stems.Add(x);
                last=x;
            }
        }
        int area=(right-left)*(bottom-top);
        if(bright<=area*.015f && dark>=area*.24f && stems.Count==0)return basic;
        if(stems.Count is not (2 or 3) || Math.Abs((last-cell.X)/cell.W-.88f)>.06f || bright<area*.047f)return null;
        for(int j=1;j<stems.Count;j++)
        {
            float dx=(stems[j]-stems[j-1])/cell.W;
            if(dx<.047f || dx>.127f)return null;
        }
        return family.SingleOrDefault(q=>q.Name==(stems.Count==2?"Greater ":"Perfect ")+basic.Name);
    }
    public Quote? Card(Frame f,Area b,Book book,out Quote? supporting)
    {
        supporting=null;
        float best=0,next=0;Quote[]? pick=null;
        var samples=new[]{.91f,.96f,1f}.Select(r=>VectorOf(f.Pixels,f.W,f.H,Inset(new(b.X,b.Y,b.H,b.H),r))).OfType<float[]>().ToArray();
        if(samples.Length==0)return null;
        foreach(var (url,items) in book.Images)
        {
            if(!vectors.TryGetValue(FileKey(url),out var reference))continue;
            float score=samples.Max(v=>Score(v,reference));
            if(score>best){next=best;best=score;pick=items;}
            else next=Math.Max(next,score);
        }
        if(best>.835f && best-next>.012f && pick?.Length==1)supporting=pick[0];
        return best>.86f && best-next>.045f && pick?.Length==1?pick[0]:null;
    }
    public List<Hit> Find(Frame f,Book book,bool exchange,CancellationToken stop=default)
    {
        var matches=new List<Hit>();
        var choices=book.Images.Where(pair=>vectors.ContainsKey(FileKey(pair.Key))).Select(pair=>
             (url:pair.Key,vec:vectors[FileKey(pair.Key)],entire:full[FileKey(pair.Key)],quotes:pair.Value)).ToArray();
        if(choices.Length==0)return matches;
        var scales=new float[]{1,.946f,.98f,1.02f};
        var exchangeScales=new float[]{.89f,.91f,.93f,.95f,.965f};
        float[] scores=new float[choices.Length];
        foreach(var (box,isExchange) in Grids.Boxes(f,exchange))
        {
            stop.ThrowIfCancellationRequested();
            Array.Clear(scores);
            foreach(var ratio in isExchange?exchangeScales:scales)
            {
                var v=VectorOf(f.Pixels,f.W,f.H,Inset(box,ratio),isExchange);
                if(v==null)continue;
                for(int i=0;i<choices.Length;i++)scores[i]=Math.Max(scores[i],Score(v,isExchange?choices[i].entire:choices[i].vec));
            }
            float best=0,second=0;int id=-1;
            for(int i=0;i<scores.Length;i++)
            {
                if(scores[i]>best){second=best;best=scores[i];id=i;}
                else if(scores[i]>second)second=scores[i];
            }
            // Adjacent outlines and DPI rounding shift icons by a pixel inside the grid.
            // Refine strong candidates only, using the same set of reference pictures.
            if(!isExchange && id>=0 && best>.79f && best<.933f && best-second>.05f)
            {
                float delta=box.W*.018f;
                foreach(float dx in new[]{-delta,0,delta})
                foreach(float dy in new[]{-delta,0,delta})
                {
                    var v=VectorOf(f.Pixels,f.W,f.H,box with{X=box.X+dx,Y=box.Y+dy});
                    if(v==null)continue;
                    best=Math.Max(best,Score(v,choices[id].vec));
                }
            }
            if(id<0 || best<(isExchange?.870f:.856f))continue;
            var pick=choices[id];
            bool strong=best-second>.024f || best>.952f && best-second>.009f;
            var q=strong && pick.quotes.Length==1?pick.quotes[0]:null;
            if(!strong && best<.91f)continue;
            if(q==null && strong && best>.874f && !isExchange && best-second>.065f)
            {
                var tier=ReadTier(f,box,pick.quotes);
                // A visible numeral is an independent cue. Require more image evidence for a plain orb.
                if(best>.906f || tier!=null && best-second>.09f && (tier.Name.StartsWith("Greater ")||tier.Name.StartsWith("Perfect ")))q=tier;
            }
            if(matches.Any(x=>x.Box.Has(box.X+box.W/2,box.MidY)))continue;
            matches.Add(new(box,isExchange?SourceKind.Exchange:SourceKind.Cell,q?.Name??"Unresolved",q,null,pick.url));
        }
        // Each selector entry is unique. Reject duplicate predictions for lookalike icons.
        var duplicates=matches.Where(t=>t.Source==SourceKind.Exchange && t.Quote!=null)
            .GroupBy(t=>t.Picture).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet();
        return matches.Select(h=>h.Source==SourceKind.Exchange && duplicates.Contains(h.Picture)?
             h with{Quote=null,Name="Unresolved",Art=null}:h).ToList();
    }
}
public static class Grids
{
    static float[] Peaks(Frame f,bool vertical,float start,float end,int cap=52)
    {
        int n=vertical?f.W:f.H;
        int m=vertical?f.H:f.W;
        int lo=Math.Max(0,(int)start),hi=Math.Min(m,(int)end);
        int delta=Math.Clamp((int)MathF.Round(f.H/365f),2,10);
        float[] profile=new float[n],peaks=new float[n];
        for(int k=lo;k<hi;k+=2)
        for(int i=0;i<n;i++)
            profile[i]+=Math.Min(cap,vertical?f.Light(i,k):f.Light(k,i));
        float scale=2f/Math.Max(1,hi-lo);
        for(int i=delta;i<n-delta;i++)
            peaks[i]=(profile[i]-(profile[i-delta]+profile[i+delta])*.5f)*scale;
        return peaks;
    }
    static float Eval(float[] peaks,float a,float step,int n)
    {
        float score=0;int count=0;
        for(int i=0;i<=n;i++)
        {
            int x=(int)MathF.Round(a+i*step);
            if(x<1 || x>=peaks.Length-1)return -1;
            float v=Math.Max(peaks[x],.76f*Math.Max(peaks[x+1],peaks[x-1]));
            if(v>=4)count++;
            score+=Math.Clamp(v,0,23);
        }
        return count>=Math.Max(3,n*.58f)?score:-1;
    }
    static (float x,float y,float step)? Lattice(Frame f,bool right)
    {
        float h=f.H,w=f.W;
        var vertical=Peaks(f,true,(right?.50f:.19f)*h,.831f*h);
        int low=right?(int)Math.Max(1,w-.94f*h):1;
        int high=right?(int)(w-.50f*h):(int)Math.Min(w-.49f*h,h*.31f);
        float left=0,step=0,best=0;
        for(int x=low;x<high;x++)
        {
            if(vertical[x]<3)continue;
            for(float p=h*.042f;p<=h*.0615f;p+=.075f)
            {
                float score=Eval(vertical,x,p,12);
                if(score>best){left=x;step=p;best=score;}
            }
        }
        if(step<1 || best<68)return null;
        var horizontal=Peaks(f,false,left,left+12*step);
        float top=0;best=0;int rows=right?5:12;
        for(int y=(int)((right?.38f:.06f)*h);y<(right?.69f:.38f)*h;y++)
        {
            float score=Eval(horizontal,y,step,rows);
            if(score>best){top=y;best=score;}
        }
        return best>5*rows?(left+.5f,top+.5f,step):null;
    }
    static IEnumerable<(float a,float b)> Pairs(float[] peaks,float size,float start,float end)
    {
        var coords=Enumerable.Range(1,peaks.Length-2).Where(i=>i>=start && i<end && peaks[i]>7 &&
            peaks[i]>peaks[i-1] && peaks[i]>=peaks[i+1]).ToArray();
        foreach(int a in coords)foreach(int b in coords)
            if(b-a>size*.934f && b-a<size*1.075f)yield return(a,b);
    }
    public static IEnumerable<(Area area,bool exchange)> Boxes(Frame f,bool exchange)
    {
        float w=f.W,h=f.H;
        var inv=Lattice(f,true);
        foreach(var side in new[]{true,false})
        {
            if(!side && exchange)continue;
            var lattice=side?inv:Lattice(f,false);
            if(lattice is not {} g)continue;
            // Extrapolate an outer row when a tooltip has occluded a boundary.
            for(int j=-1;j<=(side?5:12);j++)for(int i=-1;i<=12;i++)
            {
                Area cell=new(g.x+i*g.step,g.y+j*g.step,g.step,g.step);
                if(cell.X>=0 && cell.Y>=0 && cell.Right<=w && cell.Bottom<=h)yield return(cell,false);
            }
        }
        if(!exchange)yield break;
        float size=inv?.step*1.04f??h*.054f;
        var vx=Peaks(f,true,h*.205f,h*.76f,90);
        var vy=Peaks(f,false,w*.135f,w*.42f,90);
        var cols=Pairs(vx,size,w*.075f,w*.56f).Take(18).ToArray();
        var rows=Pairs(vy,size,h*.17f,h*.86f).Take(24).ToArray();
        foreach(var a in cols)foreach(var b in rows)
        {
            float side=a.b-a.a;
            if(Math.Abs(side-(b.b-b.a))>size*.056f)continue;
            yield return(new(a.a+.5f,b.a+.5f,side,side),true);
        }
    }
}
