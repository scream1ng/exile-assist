using System.Runtime.InteropServices;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Reflection;
using SkiaSharp;
namespace ExileAssist;

// Immutable copy of a single game client image. BGRA in physical pixel order.
public sealed class Frame(int w,int h,byte[] pixels)
{
    public int W{get;}=w;
    public int H{get;}=h;
    public byte[] Pixels{get;}=pixels.Length==checked(w*h*4) && Session.Valid(w,h)?pixels:throw new InvalidDataException("Invalid screen size.");
    public int Light(int x,int y)
    {
        int i=(y*W+x)*4;
        return (Pixels[i]+Pixels[i+1]*2+Pixels[i+2])>>2;
    }
    public static Frame Load(string path)
    {
        using var src=SKBitmap.Decode(path)??throw new InvalidDataException("Image could not be decoded");
        using var dest=new SKBitmap(src.Width,src.Height,SKColorType.Bgra8888,SKAlphaType.Opaque);
        using var g=new SKCanvas(dest);g.Clear(SKColors.Black);g.DrawBitmap(src,0,0);g.Flush();
        return new(dest.Width,dest.Height,dest.Bytes);
    }
}
public sealed record Word(string Text,Area Box,float Confidence);
public sealed record Row(Word[] Words)
{
    public string Text=>string.Join(" ",Words.Select(p=>p.Text));
    public Area Box
    {
        get{
            float x=Words.Min(w=>w.Box.X),y=Words.Min(w=>w.Box.Y);
            return new(x,y,Words.Max(w=>w.Box.Right)-x,Words.Max(w=>w.Box.Bottom)-y);
        }
    }
    public float Confidence=>Words.Average(w=>w.Confidence);
}

// Use the same public C interface and English model on Windows and in the replay tests.
public sealed class Ocr:IDisposable
{
    const string lib="ea_tesseract";
    static Ocr()
    {
        var handle=new Lazy<nint>(()=>
        {

            if(OperatingSystem.IsWindows())
            {
                var dir=Path.Combine(AppContext.BaseDirectory,"OCR");
                NativeLibrary.Load(Path.Combine(dir,"leptonica-1.87.0.dll"));
                return NativeLibrary.Load(Path.Combine(dir,"tesseract55.dll"));
            }
            if(OperatingSystem.IsMacOS())
            {
                var mac=Path.Combine(AppContext.BaseDirectory,"libtesseract.5.dylib");
                return NativeLibrary.Load(File.Exists(mac)?mac:"/opt/homebrew/lib/libtesseract.5.dylib");
            }
            var local=Path.Combine(AppContext.BaseDirectory,"libtesseract.so.5");
            return NativeLibrary.Load(File.Exists(local)?local:"libtesseract.so.5");
        });
        NativeLibrary.SetDllImportResolver(typeof(Ocr).Assembly,(id,_,_)=>id==lib?handle.Value:0);
    }
    [DllImport(lib)]static extern nint TessBaseAPICreate();
    [DllImport(lib)]static extern void TessBaseAPIDelete(nint api);
    [DllImport(lib)]static extern void TessBaseAPIClear(nint api);
    [DllImport(lib)]static extern void TessBaseAPIClearAdaptiveClassifier(nint api);
    [DllImport(lib)]static extern void TessDeleteText(nint text);
    [DllImport(lib)]static extern int TessBaseAPIInit5(nint api,byte[] bytes,int length,string lang,int oem,nint cfg,int count,nint v,nint vals,nuint n,int only);
    [DllImport(lib)]static extern void TessBaseAPISetImage(nint api,byte[] pixels,int w,int h,int bpp,int stride);
    [DllImport(lib)]static extern void TessBaseAPISetPageSegMode(nint api,int mode);
    [DllImport(lib)]static extern void TessBaseAPISetSourceResolution(nint api,int dpi);
    [DllImport(lib)]static extern int TessBaseAPISetVariable(nint api,string key,string val);
    [DllImport(lib)]static extern nint TessBaseAPIGetTsvText(nint api,int page);
    nint engine;
    public Ocr()
    {
        using var stream=typeof(Ocr).Assembly.GetManifestResourceStream("eng.traineddata")??throw new InvalidDataException("English OCR unavailable");
        var data=new byte[stream.Length];stream.ReadExactly(data);
        engine=TessBaseAPICreate();
        if(engine==0 || TessBaseAPIInit5(engine,data,data.Length,"eng",1,0,0,0,0,0,0)!=0)
        {
            Dispose();throw new InvalidDataException("English OCR did not start.");
        }
        TessBaseAPISetVariable(engine,"classify_enable_learning","0");
        TessBaseAPISetVariable(engine,"debug_file",OperatingSystem.IsWindows()?"NUL":"/dev/null");
    }
    public void Dispose(){if(engine!=0){TessBaseAPIDelete(engine);engine=0;}}

    public List<Row> Read(byte[] gray,int w,int h,int mode=11,bool digits=false)
    {
        if(w<1 || h<1 || gray.Length!=checked(w*h) || engine==0)throw new ArgumentException();
        nint str=0;
        try
        {
            TessBaseAPIClearAdaptiveClassifier(engine);
            TessBaseAPISetPageSegMode(engine,mode);
            TessBaseAPISetVariable(engine,"tessedit_char_whitelist",digits?"0123456789":"");
            TessBaseAPISetImage(engine,gray,w,h,1,w);
            TessBaseAPISetSourceResolution(engine,180);
            str=TessBaseAPIGetTsvText(engine,0);
            string raw=Marshal.PtrToStringUTF8(str)??"";
            List<Word> line=[];List<Row> rows=[];
            void push(){if(line.Count>0){rows.Add(new(line.ToArray()));line.Clear();}}
            foreach(string part in raw.Split('\n'))
            {
                if(!part.StartsWith("5\t")){push();continue;}
                var fields=part.Split('\t');
                if(fields.Length<12 || string.IsNullOrWhiteSpace(fields[11]) || !float.TryParse(fields[10],CultureInfo.InvariantCulture,out var score))continue;
                int Num(int k)=>int.Parse(fields[k],CultureInfo.InvariantCulture);
                line.Add(new(fields[11].Trim(),new(Num(6),Num(7),Num(8),Num(9)),score));
            }
            push();return rows;
        }
        finally{if(str!=0)TessDeleteText(str);TessBaseAPIClear(engine);}
    }
    public List<Row> Screen(Frame f,int method=0)
    {
        float scale=Math.Min(1,Math.Min(2200f/f.W,1240f/f.H));
        int w=(int)(f.W*scale),h=(int)(f.H*scale);
        var result=new byte[w*h];var src=f.Pixels;
        for(int y=0;y<h;y++)
        for(int x=0;x<w;x++)
        {
            int i=((int)(y/scale)*f.W+(int)(x/scale))*4;
            int b=src[i],g=src[i+1],r=src[i+2];
            int l=(30*r+59*g+11*b)/100;
            result[y*w+x]=method switch{
                0=>(byte)l,
                1=>(byte)(255-Math.Clamp((l-78)*2,0,255)),
                2=>(byte)(l>=118 && Math.Abs(r-g)<70?0:255),
                3=>(byte)(l>=106 && Math.Abs(r-g)<60 && r+g>185?0:255),
                4=>(byte)(l>=115 && Math.Abs(r-g)<65 && (b>=r*.65 || g>147)?0:255),
                _=>(byte)l
            };
        }
        var rows=Read(result,w,h);
        if(scale!=1)
            for(int n=0;n<rows.Count;n++)
                rows[n]=new(rows[n].Words.Select(p=>p with {Box=new(p.Box.X/scale,p.Box.Y/scale,p.Box.W/scale,p.Box.H/scale)}).ToArray());
        return rows;
    }
    internal Row? Detail(Frame f,Area b,int variant,bool digits)
    {
        int x=(int)b.X,y=(int)b.Y,w=(int)MathF.Ceiling(b.W),h=(int)MathF.Ceiling(b.H);
        if(x<0||y<0||x+w>f.W||y+h>f.H||h<=0 || w<=0 || w>f.W/3 || h>f.H/9)return null;
        int scale=Math.Clamp((int)MathF.Round(54f/h),1,6);
        int stride=w*scale+30,rows=h*scale+30;
        var gray=new byte[stride*rows];Array.Fill(gray,(byte)255);
        for(int r=0;r<h;r++)
        for(int c=0;c<w;c++)
        {
            int i=((y+r)*f.W+x+c)*4;
            int low=Math.Min(f.Pixels[i],Math.Min(f.Pixels[i+1],f.Pixels[i+2]));
            byte level=(byte)(variant switch{0=>255-f.Light(x+c,y+r),1=>255-Math.Clamp((low-70)*2,0,255),
                                              2=>low>152?0:255,_=>low>170?0:255});
            for(int k=0;k<scale;k++)gray.AsSpan((15+r*scale+k)*stride+15+c*scale,scale).Fill(level);
        }
        var hits=Read(gray,stride,rows,7,digits);
        return hits.Count==1?hits[0]:null;
    }
    public int? Stack(Frame f,Area box)
    {
        var a=Detail(f,box,0,false);var b=Detail(f,box,1,false);
        if(a==null || b==null || Math.Max(a.Confidence,b.Confidence)<80)return null;
        int? n=Recognition.ReadRatio(a.Text);
        return n==Recognition.ReadRatio(b.Text)?n:null;
    }
    public int? Digits(Frame f,Area cell)
    {
        if(cell.W<36 || cell.X<0 || cell.Y<0 || cell.Right>f.W || cell.Bottom>f.H)return null;
        // Start with the count's own columns, not a glint of the icon beyond it.
        int x=(int)Math.Round(cell.X),y=(int)Math.Round(cell.Y);
        int h=(int)Math.Round(cell.H*.318f);
        int Ink(float a,float b)
        {
            int n=0;
            for(int j=2;j<h;j++)for(int k=(int)(a*cell.W);k<(int)(b*cell.W);k++)
            {
                int i=((j+y)*f.W+x+k)*4;
                if(f.Pixels[i]>175 && f.Pixels[i+1]>175 && f.Pixels[i+2]>175)n++;
            }
            return n;
        }
        int left=Ink(.069f,.24f),right=Ink(.26f,.37f);
        if(left<h*.34f)return null;
        bool one=right<h*.38f;
        int? Verify(float fraction)
        {
            var box=new Area(x,y,MathF.Round(cell.W*fraction),h);
            var a=Detail(f,box,2,true);var b=Detail(f,box,3,true);
            if(a==null || b==null || a.Text!=b.Text || Math.Min(a.Confidence,b.Confidence)<60 ||
                !int.TryParse(a.Text,out int n) || n<1 || n>999 || one && n>9 || !one && n<10)return null;
            float occupied=a.Words.Sum(w=>w.Box.W)/(Math.Clamp((int)MathF.Round(54f/box.H),1,6)*cell.W);
            return occupied>a.Text.Length*.038f && occupied<a.Text.Length*.215f?n:null;
        }
        return one?(Verify(.275f)??Verify(.25f)??Verify(.30f)):(Verify(.425f)??Verify(.393f));
    }
}
