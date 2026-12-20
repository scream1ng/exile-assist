using SkiaSharp;
namespace ExileAssist;

// Fixed reference prevents an adaptive tracker from drifting into a neighbouring icon.
// Frame is a small window around the last known position, never the whole desktop.
public sealed class MapPin
{
    readonly record struct Sample(int Dx,int Dy,int B,int G,int R);
    readonly Sample[] icon,context;
    readonly int radius;
    public int OriginX{get;}
    public int OriginY{get;}
    public bool CheckAt(byte[] buf,int width,int x,int y,int range){
        X=x;Y=y;vx=vy=0;Misses=1;
        if(x<radius||x>=width-radius||y<radius||y>=buf.Length/4/width-radius)return false;
        return Follow(buf,width,0,0,true,range);
    }
    int vx,vy;
    public int Misses{get;private set;}
    public int X{get;private set;}
    public int Y{get;private set;}
    public int Reach{get;}
    public int Margin=>radius*5+Reach;
    public static int Radius(int height)=>Math.Clamp((int)Math.Round(height/85.0),9,32);
    public static int Range(int height)=>Math.Clamp(height/18,44,120);
    public static int Half(int height)=>Radius(height)*5+Range(height);
    public bool Valid=>icon.Length>=12;
    // Coordinates x,y and the capture origin are relative to the game client.
    public MapPin(int x,int y,int height,byte[] buf,int width,int ox,int oy)
    {
        OriginX=X=x;OriginY=Y=y;Reach=Range(height);radius=Radius(height);
        var points=new List<(int weight,Sample sample)>();
        var landmarks=new List<(int weight,Sample sample)>();
        int rows=buf.Length/4/width;
        for(int j=-5*radius;j<=5*radius;j++)for(int i=-5*radius;i<=5*radius;i++){
            int u=x-ox+i,v=y-oy+j;
            if(u<2||v<2||u>=width-2||v>=rows-2)continue;
            int d=i*i+j*j,p=4*(v*width+u);
            int b=buf[p],g=buf[p+1],r=buf[p+2],peak=Math.Max(r,Math.Max(g,b));
            if(peak<87)continue;
            int L(int k)=>buf[k]+buf[k+1]+buf[k+2];
            int contrast=(L(p)-Math.Min(Math.Min(L(p-8),L(p+8)),Math.Min(L(p-8*width),L(p+8*width))))/3;
            if(contrast<24)continue;
            int weight=contrast+peak/3+Math.Abs(b-r)/2;
            var sample=new Sample(i,j,b,g,r);
            if(d<=radius*radius)points.Add((weight,sample));
            else if(d>=4*radius*radius && (b>r+5||r>b+40||peak>155))landmarks.Add((weight,sample));
        }
        Sample[] Pick(List<(int weight,Sample sample)> list,int gap,int max){
            List<Sample> result=[];
            foreach(var v in list.OrderByDescending(q=>q.weight)){
                var a=v.sample;
                if(result.Any(s=>Math.Abs(s.Dx-a.Dx)<gap && Math.Abs(s.Dy-a.Dy)<gap))continue;
                result.Add(a);if(result.Count==max)break;
            }
            return result.ToArray();
        }
        icon=Pick(points,Math.Max(2,radius/6),56);
        context=Pick(landmarks,Math.Max(4,radius/2),48);
    }
    public bool Follow(byte[] buf,int width,int ox,int oy,bool guided=false,int search=0)
    {
        if(!Valid||(!guided && Misses>=3))return false;
        int rows=buf.Length/4/width;
        double Cost(Sample[] samples,int x,int y,int count,double stop){
            int sum=0;
            for(int i=0;i<count;i++){
                var s=samples[i];int a=x+s.Dx,b=y+s.Dy;
                if((uint)a>=width||(uint)b>=rows)sum+=80;
                else{
                    int p=(b*width+a)*4;
                    sum+=Math.Min(80,(Math.Abs(buf[p]-s.B)+Math.Abs(buf[p+1]-s.G)+Math.Abs(buf[p+2]-s.R))/3);
                }
                if(sum>stop*count)return 100;
            }
            return (double)sum/count;
        }
        int px=X-ox,py=Y-oy;
        List<(double cost,int dx,int dy,double bg)> candidates=[];
        int span=search==0?Reach:search;
        for(int dy=-span;dy<=span;dy++)for(int dx=-span;dx<=span;dx++){
            int x=px+dx,y=py+dy;
            if(x<radius||y<radius||x>=width-radius||y>=rows-radius)continue;
            if(Cost(icon,x,y,8,42)>42)continue;
            double err=Cost(icon,x,y,icon.Length,34);
            if(err>34)continue;
            double bg=context.Length>=6?Cost(context,x,y,context.Length,90):0;
            double drift=Math.Sqrt((dx-vx)*(dx-vx)+(dy-vy)*(dy-vy));
            candidates.Add((err+bg*.32+Math.Min(6,drift*.12),dx,dy,bg));
        }
        if(candidates.Count>0){
            var best=candidates.MinBy(p=>p.cost);
            bool ambiguous=candidates.Any(p=>p.cost<best.cost+5 && Math.Abs(p.dx-best.dx)+Math.Abs(p.dy-best.dy)>radius);
            bool far=Math.Abs(vx-best.dx)+Math.Abs(vy-best.dy)>Reach*.62;
            if((!guided || Misses==0 || (Math.Abs(best.dx)+Math.Abs(best.dy)<=Math.Max(radius,search) && best.cost<36))&&!ambiguous&&best.cost<45&&(!far || (context.Length>=6 && best.bg<42))){
                vx=best.dx;vy=best.dy;X+=vx;Y+=vy;Misses=0;return true;
            }
        }
        Misses++;return false;
    }
    internal void Offset(int x,int y){X+=x;Y+=y;}
    internal bool Nearby(int x,int y)=>Math.Abs(x-X)<=radius && Math.Abs(y-Y)<=radius;
}

public sealed class Towers
{
    readonly List<MapPin> pins=[];
    public int Count=>pins.Count;
    public int Visible=>pins.Count(p=>p.Misses==0);
    public (int X,int Y,bool Visible) At(int i)=>(pins[i].X,pins[i].Y,pins[i].Misses==0);
    public string Add(int x,int y,Func<MapPin> capture)
    {
        int i=pins.FindIndex(p=>p.Misses==0&&p.Nearby(x,y));
        if(i>=0){
            var p=pins[i];pins.RemoveAt(i);pins.Insert(0,p);return "Top tower";
        }
        var fresh=capture();
        if(!fresh.Valid)return "Aim at icon";
        pins.Add(fresh);return "";
    }
    public void Clear()=>pins.Clear();
    // Use the common map displacement to predict where a temporarily hidden icon
    // should reappear. Never draw that prediction until the icon matches again.
    public void Track(Func<MapPin,bool,bool> follow)
    {
        List<(int x,int y)> moves=[];
        List<MapPin> hidden=[];
        foreach(var p in pins){
            int x=p.X,y=p.Y;
            if(p.Misses>0){hidden.Add(p);continue;}
            if(follow(p,false))moves.Add((p.X-x,p.Y-y));
            else hidden.Add(p);
        }
        if(moves.Count==0){
            foreach(var p in hidden)if(p.Misses>0 && p.Misses<3)follow(p,false);
            return;
        }
        int dx=moves.OrderBy(m=>m.x).ElementAt(moves.Count/2).x;
        int dy=moves.OrderBy(m=>m.y).ElementAt(moves.Count/2).y;
        foreach(var p in hidden){
            p.Offset(dx,dy);
            follow(p,true);
        }
    }
}
public sealed partial class Renderer
{
    public SKBitmap TowerBadge(int h,int rank,CurrencyMode tier=CurrencyMode.Exalted)
    {
        float k=Math.Clamp(h/1080f,.90f,2f);int a=(int)Math.Ceiling(17*k);
        var img=new SKBitmap(2*a,2*a,SKColorType.Bgra8888,SKAlphaType.Premul);
        using var c=new SKCanvas(img);c.Clear(SKColors.Transparent);c.Translate(a,a);c.Scale(k);
        string ink=Ink(tier.ToString().ToLowerInvariant());
        using var paint=new SKPaint{IsAntialias=true,Style=SKPaintStyle.Stroke};
        foreach(var style in new[]{(3.1f,"#F008161A"),(1.35f,ink)}){
            paint.Color=SKColor.Parse(style.Item2);paint.StrokeWidth=style.Item1;
            c.DrawCircle(0,0,8.1f,paint);
            if(tier==CurrencyMode.Divine)c.DrawCircle(0,0,10.4f,paint);
        }
        float r=rank<10?6.25f:8;
        Dot(c,7,-8,r+1.1f,"#09141D");Dot(c,7,-8,r,ink);
        Text(c,rank.ToString(),7,-8,9.8f,"#09141D",SKTextAlign.Center,limit:r*1.8f);
        return img;
    }
}
