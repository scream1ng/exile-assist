using System.Text.RegularExpressions;
namespace ExileAssist;
public static class Rewards
{
    static bool Paper(Frame f,int x,int y)
    {
        int i=(y*f.W+x)*4;
        int delta=f.Pixels[i+2]-f.Pixels[i];
        return f.Pixels[i+1]>127 && delta>7 && delta<95;
    }
    public static IEnumerable<Area> Bands(Frame f)
    {
        int min=Math.Clamp(f.H/12,90,156);
        List<(int y,int end)> edges=[];
        for(int y=0;y<f.H;y++)
        {
            int n=0;
            for(int x=0;x<f.W;x++)
            {
                if(Paper(f,x,y)){n++;continue;}
                if(n>min)edges.Add((y,x));
                n=0;
            }
        }
        // A run of aligned right edges remains even when the name has dark letters.
        foreach(var cluster in edges.GroupBy(p=>p.end/14).Where(g=>g.Count()>=10).OrderByDescending(g=>g.Count()).Take(10))
        {
            int right=cluster.Select(p=>p.end).Order().ElementAt(cluster.Count()/2);
            int x0=Math.Max(0,right-min);
            int start=-1;
            List<Area> rows=[];
            for(int y=0;y<f.H;y++)
            {
                int count=0;
                for(int x=x0;x<right;x+=2)if(Paper(f,x,y))count++;
                if(count>min*.17f)
                {
                    if(start<0)start=y;
                    continue;
                }
                if(start<0)continue;
                if(y+5<f.H){int ahead=0;for(int x=x0;x<right;x+=2)if(Paper(f,x,y+5))ahead++;if(ahead>min*.17f)continue;}
                int h=y-start;
                if(h>=21 && h<=2*Math.Clamp(f.H*.088f,72,200) && right>=h*3 && cluster.Any(e=>e.y>=start&&e.y<y))
                    rows.Add(new(0,start,right,h));
                start=-1;
            }
            float limit=Math.Clamp(f.H*.088f,72,200);
            // Infer the text strip independently for each card. A short card
            // may be sandwiched between two double-height recipes or vice versa.
            foreach(var r in rows)
            {
                bool Adjacent(float unit)=>rows.Any(q=>{
                    float gap=Math.Max(q.Y-r.Bottom,r.Y-q.Bottom);
                    float ratio=q.H/unit;
                    return gap>=1 && gap<=.35f*unit &&
                        (Math.Abs(ratio-1)<.24f || Math.Abs(ratio-1.9f)<.32f);
                });
                if(r.H>=42 && Adjacent(r.H*.53f))
                    yield return r with{Y=r.Bottom-r.H*.47f,H=r.H*.47f};
                if(r.H<=limit && Adjacent(r.H))
                {
                    yield return r;
                    // Allow a fallback strip when the final row blends into
                    // the parchment below the list.
                    float next=r.Y+r.H*1.21f;
                    if(next+r.H<f.H && Paper(f,right-25,(int)next+6))
                        yield return r with{Y=next};
                }
            }
        }
    }
    public static (string name,int quantity)? Split(string text)
    {
        // The small serif 1 can be read as i, I or l. Only accept these
        // as a standalone single quantity before x and an exact item name.
        var m=Regex.Match(text,@"(?<![a-zA-Z0-9|])([1-9][0-9]?|[Iil])\s*[xX×]\s*(.+)$");
        if(!m.Success)return null;
        string count=m.Groups[1].Value;
        int qty=count is "I" or "i" or "l"?1:int.Parse(count,System.Globalization.CultureInfo.InvariantCulture);
        return (m.Groups[2].Value,qty);
    }
    public static (Quote? item,int quantity) ParseReward(string text,Book book)
    {
        if(Split(text) is not var (name,qty))return default;
        var key=Book.Clean(name);
        // Recover merged words without editing letters, numeric levels or tiers.
        if(!book.Names.TryGetValue(key,out var items) &&
            !book.CompactNames.TryGetValue(key.Replace(" ",""),out items))return default;
        if(items.Length!=1||items[0].Stash)return default;
        return (items[0],qty);
    }
    // Locate the parchment margin independently from the name.
    static int Margin(Frame f,int left,int right,int mid,int h)
    {
        int start=left,gap=0;
        for(int x=left;x>=Math.Max(0,right-16*h);x--){
            int paper=0;
            for(int y=mid-h/3;y<=mid+h/3;y+=3)if(Paper(f,x,y))paper++;
            if(paper>=h*.065f){start=x;gap=0;}
            else if(++gap>h*.22f)break;
        }
        return start;
    }
    public static List<Hit> Find(Frame f,Book book,Ocr engine,CancellationToken token,Contrast profile=Contrast.Auto,ScanTrace? trace=null,List<RuneRow>? runes=null)
    {
        var list=new List<Hit>();
        int shift=profile switch{Contrast.Dim=>-18,Contrast.Bright=>18,_=>0};
        foreach(var rect in Bands(f))
        {
            token.ThrowIfCancellationRequested();
            int right=(int)rect.Right,mid=(int)rect.MidY,h=(int)rect.H;
            if(list.Any(i=>Math.Abs(i.Box.Right-right)<h && Math.Abs(i.Box.MidY-mid)<h*.5f))continue;
            // Repeated spaces in aligned names also form vertical edges.
            // Require a break in the paper immediately outside the card.
            bool border=false;
            for(int x=right;x<Math.Min(f.W,right+5);x++){
                int outside=0;
                for(int y=mid-h*2/5;y<=mid+h*2/5;y++)
                    if(Paper(f,x,y))outside++;
                if(outside<h*.24f){border=true;break;}
            }
            if(!border)continue;
            int edge=right;
            while(right>edge-16 && !Paper(f,right-2,mid))right--;
            if(right<=edge-16)right=edge;
            int last=right,left=right;
            int top=mid-(int)(h*.3),bottom=mid+(int)(h*.3);
            for(int x=right-3;x>=Math.Max(0,right-h*14);x--)
            {
                int ink=0;
                for(int y=top;y<bottom;y++)if(f.Light(x,y)<98+shift)ink++;
                // A vertical rule between the recipe symbols and quantity runs
                // almost the full row height. Never parse it as digits.
                if(right-x>h*1.5 && ink>=(bottom-top)*.85 &&
                   f.Light(x,mid-h*2/5)<135 && f.Light(x,mid+h*2/5)<135)break;
                if(ink>=1){left=x;last=x;}
                if(last-x>h*.36)break;
            }
            if(right-left<h*1.5)continue;
            string sample="";
            string[][]? recipes=null;
            foreach(int threshold in new[]{0,110,86,-1})
            {
                token.ThrowIfCancellationRequested();
                if(threshold!=0 && trace!=null)trace.Retries++;
                // Native size is an independent retry for high-DPI glyphs.
                int zoom=threshold<0?1:2;
                int w=(right-left+18)*zoom,height=(bottom-top+12)*zoom;
                byte[] pixels=new byte[w*height];Array.Fill(pixels,(byte)255);
                for(int y=top;y<bottom;y++)for(int x=left;x<right-1;x++)
                {
                    int lum=f.Light(x,y)-shift;
                    byte v=(byte)(threshold<=0?Math.Clamp((lum-46)*2,0,255):lum<threshold?0:255);
                    int p=((6+y-top)*w+9+x-left)*zoom;
                    pixels[p]=v;
                    if(zoom==2)pixels[p+1]=pixels[p+w]=pixels[p+w+1]=v;
                }
                var text=string.Join(" ",engine.Read(pixels,w,height,7).Select(r=>r.Text));
                recipes??=Runeshapes.Find(text);
                var (item,qty)=ParseReward(text,book);
                if(item==null){
                    if(text.Length>sample.Length)sample=text;
                    continue;
                }
                trace?.Record(mid,h,text,item,qty);
                sample="";
                int start=Margin(f,left,right,mid,h);
                var band=new Area(start,mid-h*.46f,right-start,h*.92f);
                list.Add(new Hit(new(left,top,right-left,bottom-top),SourceKind.Reward,item.Name,item,qty){RewardBand=band});
                break;
            }
            if(sample.Length>0)trace?.Record(mid,h,sample,null,0);
            if(runes!=null && recipes!=null && !runes.Any(r=>Math.Abs(r.Strip-mid)<h*.5f) &&
               Runeshapes.Read(f,new(Margin(f,left,right,mid,h),mid-h/2f,0,h),recipes) is {} row)runes.Add(row);
        }
        return list;
    }
}
