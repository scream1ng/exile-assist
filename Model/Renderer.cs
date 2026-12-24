using SkiaSharp;

namespace ExileAssist;

public sealed partial class Renderer : IDisposable
{
    private static Stream Asset(string path) =>
        typeof(Renderer).Assembly.GetManifestResourceStream(path) ?? throw new FileNotFoundException(path);
    static SKTypeface FontFile(string name)
    {
        using var f=Asset(name);
        using var bytes = SKData.Create(f);
        return SKTypeface.FromData(bytes) ?? throw new InvalidDataException(name);
    }
    readonly SKTypeface regular=FontFile("Inter_400Regular.ttf");
    readonly SKTypeface bold=FontFile("Inter_700Bold.ttf");
    readonly Dictionary<string,SKImage> cache=[];
    readonly SKPaint raster=new(){IsAntialias=true};
    static readonly SKSamplingOptions Bilinear=new(SKFilterMode.Linear);
    SKImage Art(string name)
    {
        if(!cache.TryGetValue(name,out var image))
        {
            using var f=Asset(name+(name is "divine" or "exalted"?".webp":".png"));
            using var pixels=SKBitmap.Decode(f) ?? throw new InvalidDataException(name);
            pixels.SetImmutable();
            image=SKImage.FromBitmap(pixels);
            cache.Add(name,image);
        }
        return image;
    }
    public void Dispose()
    {
        foreach(var item in cache.Values)item.Dispose();
        cache.Clear();regular.Dispose();bold.Dispose();raster.Dispose();
    }

    static SKRect R(Area a)=>SKRect.Create(a.X,a.Y,a.W,a.H);
    static SKColor C(string hex)=>SKColor.Parse(hex);
    static void Box(SKCanvas c, Area a,float radius, string bg,string? outline=null,float thickness=1)
    {
        using var paint=new SKPaint{Color=C(bg),IsAntialias=true};
        c.DrawRoundRect(R(a),radius,radius,paint);
        if(outline==null)return;
        paint.Style=SKPaintStyle.Stroke;paint.StrokeWidth=thickness;paint.Color=C(outline);
        var r=R(a);r.Inflate(-thickness*.5f,-thickness*.5f);
        c.DrawRoundRect(r,radius,radius,paint);
    }
    static void Dot(SKCanvas c,float x,float y,float radius,string color)
    {
        using var paint=new SKPaint{Color=C(color),IsAntialias=true};
        c.DrawCircle(x,y,radius,paint);
    }
    void Text(SKCanvas c,string text,float x,float y,float size,string color,
              SKTextAlign align=SKTextAlign.Left,bool strong=true,float limit=10000)
    {
        text=MacKeys.Local(text);
        using var font=new SKFont(strong?bold:regular,size){Edging=SKFontEdging.Antialias,Subpixel=true};
        using var paint=new SKPaint{Color=C(color),IsAntialias=true};
        float width=font.MeasureText(text);
        if(width>limit)font.Size*=limit/width;
        float baseLine=y+font.Metrics.CapHeight*.5f;
        c.DrawText(text,x,baseLine,align,font,paint);
    }
    void Sprite(SKCanvas c,string img,Area? crop, Area box)
    {
        var im=Art(img);
        var src=crop??new Area(0,0,im.Width,im.Height);
        c.DrawImage(im,R(src),R(box),Bilinear,raster);
    }
    static SKBitmap Bitmap(int w,int h)
    {
        if(!Session.Valid(w,h)) throw new ArgumentOutOfRangeException("Unsupported game window size");
        return new SKBitmap(new SKImageInfo(w,h,SKColorType.Bgra8888,SKAlphaType.Premul));
    }

    public static SKBitmap AppMark(int size)
    {
        var bmp=new SKBitmap(size,size,SKColorType.Bgra8888,SKAlphaType.Premul);
        using var c=new SKCanvas(bmp);
        c.Clear(SKColors.Transparent);c.Scale(size/64f);
        Box(c,new(1,1,62,62),15,"#101D23","#33565E",2);
        using var p=new SKPaint{Color=C("#49E3C8"),IsAntialias=true,Style=SKPaintStyle.Stroke,
            StrokeWidth=5,StrokeJoin=SKStrokeJoin.Round,StrokeCap=SKStrokeCap.Round};
        using var hex=new SKPath();
        hex.MoveTo(32,10);hex.LineTo(52,21);hex.LineTo(52,43);hex.LineTo(32,54);
        hex.LineTo(12,43);hex.LineTo(12,21);hex.Close();
        c.DrawPath(hex,p);
        c.DrawLine(22,32,42,32,p);
        Dot(c,32,32,5,"#F2FFFE");
        return bmp;
    }
}
