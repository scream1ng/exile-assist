namespace ExileAssist;
public static class Cards
{
    // The first two long vertical seams establish column pitch. Confirm repeated
    // horizontal borders before treating a region as a three-column selector.
    public static List<Area> Locate(Frame f)
    {
        int w=f.W,h=f.H;
        float[] dx=new float[w];
        for(int y=h/7;y<h*6/7;y+=3)
        for(int x=2;x<w-1;x++)
            dx[x]+=(f.Light(x,y)-f.Light(x-1,y))*4.2f/h;
        var candidates=Enumerable.Range(1,w-2).Where(x=>dx[x]<-10).OrderBy(x=>dx[x]).Take(36).ToArray();
        float best=0; List<Area> result=[];
        foreach(int a in candidates)foreach(int b in candidates)
        {
            int p=b-a,span=(int)Math.Round(p*.963),height=(int)Math.Round(p*.176);
            if(p<h*.158 || p>h*.26 || a+2*p+span>w || a<p*.28)continue;
            if(a>p+1 && dx[a-p]<-10 && dx[a-p+span]>8)continue;
            int end=Enumerable.Range(a+span-3,7).MaxBy(x=>dx[x]);
            if(dx[end]<9)continue;
            span=end-a;
            float Edge(int x,int y)
            {
                float sum=0;
                for(int k=4;k<span-4;k+=3)sum+=Math.Clamp(f.Light(x+k,y)-f.Light(x+k,y-1),-80,80);
                return sum*3/span;
            }
            List<Area> boxes=[];
            {
                int x=a;
                for(int y=height;y<h-height-4;y++)
                {
                    if(Edge(x,y)>-17)continue;
                    int bottom=Enumerable.Range(y+height-3,7).MaxBy(k=>Edge(x,k));
                    if(Edge(x,bottom)<10 && Edge(x,y)>-34)continue;
                    if(Math.Abs(bottom-y-height)>1)bottom=y+height;
                    for(int j=0;j<3;j++)
                    {
                        int xx=x+j*p;
                        if(xx+span>w)continue;
                        int gold=0;
                        for(int r=y+2;r<bottom-2;r+=2)for(int t=xx+height;t<xx+span-3;t+=2)
                        {
                            int i=(r*w+t)*4;
                            if(f.Pixels[i+2]>145 && f.Pixels[i+1]>125 && f.Pixels[i+2]-f.Pixels[i]>22)gold++;
                        }
                        if(gold>height*.45f)boxes.Add(new(xx,y,span,bottom-y));
                    }
                    y=bottom;
                }
            }
            float rank=boxes.Count+(-dx[a]-dx[b]+dx[end])*.31f;
            if(boxes.Count>=5 && boxes.Count(t=>t.X==a)>=3 && rank>best){best=rank;result=boxes;}
        }
        return result;
    }
    static bool Close(string a,string b)
    {
        if(Math.Abs(a.Length-b.Length)>1 || a.Length<9)return false;
        if(a.Length<b.Length)return Close(b,a);
        int i=0;
        while(i<b.Length && a[i]==b[i])i++;
        return i==b.Length || a[(i+1)..]==b[(i+(a.Length==b.Length?1:0))..];
    }
    public static List<Hit> Read(Frame frame,List<Area> cells,Book book,Ocr? engine,IconIndex icons,CancellationToken token)
    {
        var index=book.Items.Where(q=>!q.Stash).GroupBy(q=>q.Title.Replace(" ","")).Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.First());
        List<Hit> list=[];
        foreach(var box in cells)
        {
            token.ThrowIfCancellationRequested();
            var q=icons.Card(frame,box,book,out var support);
            if(q==null && engine!=null)
            {
                int h=(int)box.H,w=(int)box.W-h-4;
                int stride=w*2+24;var data=new byte[stride*(h*2+24)];Array.Fill(data,(byte)255);
                for(int y=2;y<h-2;y++)for(int x=0;x<w;x++)
                {
                    int i=((int)(box.Y+y)*frame.W+(int)box.X+h+2+x)*4;
                    var pix=frame.Pixels;
                    if(pix[i+2]<145||pix[i+1]<123||pix[i+2]-pix[i]<20)continue;
                    int d=(12+2*y)*stride+12+2*x;
                    data[d]=data[d+1]=data[d+stride]=data[d+stride+1]=0;
                }
                string key=Book.Clean(string.Join(' ',engine.Read(data,stride,h*2+24,6).Select(r=>r.Text))).Replace(" ","");
                q=index.GetValueOrDefault(key);
                if(q==null)
                {
                    var near=index.Where(t=>Close(key,t.Key)).Select(t=>t.Value).Take(2).ToArray();
                    if(near.Length==1)q=near[0];
                }
                if(q==null && support!=null)
                {
                    var title=support.Title.Replace(" ","");
                    if(title.Length>=14 && key.StartsWith(title[..8]) && key.Contains(title[^4..]))q=support;
                }
            }
            if(q!=null)list.Add(new(box,SourceKind.Card,q.Name,q,1));
        }
        return list;
    }
}
