using System.Text.RegularExpressions;
namespace ExileAssist;
public sealed partial class IconIndex
{
    readonly Dictionary<string,float[]> gemVectors=new();
    public List<Hit> GemHeaders(Frame f,Book book,Ocr ocr,CancellationToken stop)
    {
        List<Hit> hits=[];
        var refs=book.Images.Where(p=>gemVectors.ContainsKey(FileKey(p.Key)))
            .Select(p=>(art:gemVectors[FileKey(p.Key)],items:p.Value)).ToArray();
        if(refs.Length==0)return hits;
        float u=f.H/1157f;
        if(f.W<680*u)return hits;
        int left=(int)(26*u),end=(int)(94*u);
        // The gem stash has twelve columns. Locate actual title strips after scrolling.
        // Even unreadable titles are boundaries so levels cannot bleed into the next group.
        List<(int level,float mid)> headers=[];
        int start=-1,last=-1;
        for(int y=(int)(198*u);y<(int)(807*u);y++){
            int ink=0;
            for(int x=left;x<end;x++)if(f.Light(x,y)>130)ink++;
            if(ink>=2*u){if(start<0)start=y;last=y;continue;}
            if(start<0 || y-last<=Math.Max(1,(int)u))continue;
            float mid=(start+last+1)/2f, height=(last-start+1)/u;
            start=-1;
            if(height<6 || height>14)continue;
            int dark=0;
            for(int i=0;i<40;i++)if(f.Light((int)((102+i*13)*u),(int)mid)<38)dark++;
            if(dark<35)continue;
            stop.ThrowIfCancellationRequested();
            Area text=new(left,mid-8*u,end-left,16*u);
            int parsed=0;
            foreach(int v in new[]{0,1,2}){
                var row=ocr.Detail(f,text,v,false);
                if(row==null || row.Confidence<60)continue;
                var m=Regex.Match(row.Text,@"^LEVEL\s*(\d{1,2})$",RegexOptions.IgnoreCase);
                if(m.Success && int.TryParse(m.Groups[1].Value,out int level) && level is >=1 and <=20){
                    parsed=level;break;
                }
            }
            headers.Add((parsed,mid));
        }
        const float pitch=51.42f;
        for(int i=0;i<headers.Count;i++){
            var (level,mid)=headers[i];
            if(level==0)continue;
            var found=new List<Quote>();
            float bound=i+1<headers.Count?headers[i+1].mid-14*u:805*u;
            for(float y=mid+14*u;y+31*u<=bound && y<mid+140*u;y+=pitch*u)
            for(int col=0;col<12;col++){
                stop.ThrowIfCancellationRequested();
                Area cell=new((21.7f+pitch*col)*u,y,pitch*u,pitch*u);
                float best=0,second=0;
                Quote[]? group=null;
                // Compare the upper portion only. Roman numerals cover the lower artwork.
                var samples=new[]{.94f,.98f,1f}.Select(r=>VectorOf(f.Pixels,f.W,f.H,Inset(cell,r),true,true)).OfType<float[]>().ToArray();
                if(samples.Length==0)continue;
                foreach(var pair in refs){
                    float score=samples.Max(sample=>Score(sample,pair.art));
                    if(score>best){second=best;best=score;group=pair.items;}
                    else second=Math.Max(second,score);
                }
                if(best<.84f || best-second<.1f || group==null)continue;
                var item=group.FirstOrDefault(q=>q.Feed=="UncutGems" && q.Id.EndsWith("-"+level,StringComparison.Ordinal));
                if(item!=null && !found.Contains(item))found.Add(item);
            }
            for(int j=0;j<found.Count;j++){
                var item=found[j];
                hits.Add(new(new((102+174*j)*u,mid-11*u,168*u,22*u),SourceKind.GemHeader,item.Name,item,1));
            }
        }
        return hits;
    }
}
