namespace ExileAssist;

// A sparse record of the expanded map. No captured frames are retained.
// Align directly against known views instead of accumulating rounded frame deltas.
public sealed class MapMemory
{
    readonly record struct Feature(int X,int Y);
    sealed record View(int X,int Y,Feature[] Points);
    sealed record Slot(int Number,int X,int Y,int AnchorX,int AnchorY,CurrencyMode Tier=CurrencyMode.Exalted);
    readonly List<Slot> slots=[];
    readonly List<View> views=[];
    readonly int w,h,cols,step,cell;
    readonly byte[] mask;
    readonly int[] votes;
    readonly Feature[] grid;
    readonly List<Feature> samples=new(6000);
    readonly List<Feature> candidates=new(12000);
    int x,y,retry,misses,vx,vy;
    bool steady;
    public bool Moving=>aligned && (vx!=0||vy!=0);
    bool aligned;
    int nextNumber=1;
    public int Number(int i)=>slots[i].Number;
    public bool Remove(int number){
        int i=slots.FindIndex(s=>s.Number==number);
        if(i<0)return false;
        slots.RemoveAt(i);
        return true;
    }
    // Select from the rendered frame, even if the next capture has moved.
    public readonly record struct Marker(int Number,int X,int Y);
    public static int Pick(IEnumerable<Marker> visible,int x,int y,int height){
        float scale=Math.Clamp(height/1080f,.9f,2f),best=float.MaxValue;
        int selected=0;
        foreach(var m in visible){
            float dx=(x-m.X)/scale,dy=(y-m.Y)/scale;
            float centre=dx*dx+dy*dy;
            float badge=(dx-7)*(dx-7)+(dy+8)*(dy+8);
            if(centre>144 && badge>81)continue;
            float distance=Math.Min(centre,badge);
            if(distance<best){best=distance;selected=m.Number;}
        }
        return selected;
    }
    public int Count=>slots.Count;
    public CurrencyMode Tier(int i)=>slots[i].Tier;
    public bool Located=>aligned;
    public int Visible=>Enumerable.Range(0,Count).Count(i=>At(i).Visible);
    public (int X,int Y,bool Visible) At(int i){
        var point=slots[i];
        // Only the displayed position may coast through a single obscured frame.
        int u=point.X+x,v=point.Y+y;
        if(steady && misses>0){u+=vx;v+=vy;}
        return (u,v,aligned && u>=0 && u<w && v>=0 && v<h);
    }
    public MapMemory(int width,int height){
        w=width;h=height;step=h>=1000?2:1;cell=Math.Max(12,h/56);
        cols=(2*w+7)/4+2;
        votes=new int[cols*((2*h+7)/4+2)];
        mask=new byte[w*h];grid=new Feature[(w/cell+1)*(h/cell+1)];
    }
    // Use thin violet map contours.
    // Reject broad areas of scenery and exclude the edges with fixed UI.
    Feature[] Extract(byte[] a){
        Array.Clear(mask);Array.Clear(grid);samples.Clear();
        int gap=Math.Max(3,h/270),stride=w*4,m=4*gap,n=stride*gap;
        int L(int i)=>a[i]+a[i+1]+a[i+2];
        candidates.Clear();
        for(int j=h/18;j<h*89/100;j+=step)
        for(int i=w/32;i<w-w/32;i++){
            if(j<h/6 && (i<w/4||i>w*3/4))continue;
            int p=j*stride+4*i,b=a[p],g=a[p+1],r=a[p+2];
            // Isolate the violet overlay. Warm fire, floating labels, the player's
            // blue health bar and the gold pins move independently of the map.
            if(b<86 || b>212 || b-r<7 || b-g<9 || b-g>68 || Math.Abs(r-g)>22 || r<58)continue;
            int lum=r+g+b;
            int hor=lum-Math.Max(L(p-m),L(p+m)),ver=lum-Math.Max(L(p-n),L(p+n));
            if(Math.Max(hor,ver)<34)continue;
            
            var f=new Feature(i,j);
            mask[j*w+i]=1;
            int index=(j/cell)*(w/cell+1)+i/cell;
            if(grid[index].Y==0)grid[index]=f;
            candidates.Add(f);
        }
        int skip=Math.Max(1,(candidates.Count+5999)/6000);
        for(int k=0;k<candidates.Count;k+=skip)samples.Add(candidates[k]);
        var points=grid.Where(f=>f.Y!=0).ToArray();
        if(points.Length<=400)return points;
        return Enumerable.Range(0,400).Select(idx=>points[idx*points.Length/400]).ToArray();
    }
    bool Align(View v,out int tx,out int ty){
        tx=ty=0;
        Array.Clear(votes);
        foreach(var f in v.Points)
            foreach(var g in samples){
                int p=(g.Y-f.Y+h)/4*cols+(g.X-f.X+w)/4;
                votes[p]++;
            }
        int best=0,bin=0;
        // Merge four adjacent bins to keep an exact shift straddling bins together.
        for(int p=0;p<votes.Length-cols-1;p++){
            if(votes[p]==0)continue;
            int n=votes[p]+votes[p+1]+votes[p+cols]+votes[p+cols+1];
            if(n>best){best=n;bin=p;}
        }
        if(best<9)return false;
        int cx=bin%cols*4-w,cy=bin/cols*4-h;
        return Refine(v,cx,cy,-1,8,false,out tx,out ty);
    }
    bool Refine(View v,int cx,int cy,int low,int high,bool local,out int tx,out int ty){
        tx=ty=0;
        int score=0;
        for(int dy=cy+low;dy<=cy+high;dy++)
        for(int dx=cx+low;dx<=cx+high;dx++){
            int hits=0,exact=0,seen=0,minX=w,maxX=0,minY=h,maxY=0;
            foreach(var f in v.Points){
                int i=f.X+dx,j=f.Y+dy;
                if(i<w/32||i>=w-w/32||j<h/18||j>=h*89/100)continue;
                seen++;
                int offset=j*w+i;
                if(mask[offset]!=0)exact++;
                else if((j-h/18)%step!=0)offset-=w;
                if(mask[offset]==0 && mask[offset-1]==0 && mask[offset+1]==0 &&
                  mask[offset+w*step]==0 && mask[offset+w*step-1]==0 && mask[offset+w*step+1]==0)continue;
                hits++;minX=Math.Min(i,minX);maxX=Math.Max(i,maxX);minY=Math.Min(j,minY);maxY=Math.Max(j,maxY);
            }
            int quality=hits+exact*2;
            if(local && (hits<seen*.52 || quality<seen*.85))continue;
            if(quality>score && hits>=Math.Max(9,seen*.16) && (maxX-minX>w/6||maxY-minY>h/4)){
                score=quality;tx=v.X+dx;ty=v.Y+dy;
            }
        }
        return score>0 && (!local || (Math.Abs(tx-v.X-cx)<high && Math.Abs(ty-v.Y-cy)<high));
    }
    int Distance(View a)=>Math.Max(Math.Abs(a.X-x),Math.Abs(a.Y-y));
    void Remember(Feature[] points,bool force=false){
        if(points.Length<10 || views.Any(a=>Distance(a)<(force?h/14:h/4)))return;
        if(views.Count>=22){
            int i=views.FindIndex(a=>!slots.Any(t=>Math.Abs(a.X-t.AnchorX)<h/12 && Math.Abs(a.Y-t.AnchorY)<h/12));
            if(i>=0)views.RemoveAt(i);
            else if(!force)return;
        }
        views.Add(new(x,y,points));
    }
    Feature[] latest=[];
    // Drop the previous screen position while keeping reference views and ranks.
    // The first frame after a focus change must establish a fresh alignment.
    public void Suspend(){aligned=steady=false;misses=4;vx=vy=0;}
    public void Update(byte[] pixels){
        latest=Extract(pixels);
        if(slots.Count==0){aligned=true;misses=0;return;}
        bool locked=false;
        if(latest.Length>=9&&views.Count>0){
            var ordered=views.OrderBy(Distance).ToArray();
            // Prefer nearby keyframes. Cycle through older ones after a discontinuity.
            for(int j=0;j<Math.Min(3,ordered.Length);j++){
                int ix=j==0?0:1+(retry++%(ordered.Length-1));
                var view=ordered[ix];
                // Search near the predicted location, then fall back to global alignment.
                int xx,yy;
                if(!(j==0 && aligned && misses==0 &&
                    Refine(view,x-view.X+vx,y-view.Y+vy,-4,4,true,out xx,out yy))
                    && !Align(view,out xx,out yy))continue;
                int frames=misses+1;
                if(aligned && vx==0 && vy==0 && Math.Abs(xx-x)<=1 && Math.Abs(yy-y)<=1){xx=x;yy=y;}
                int dx=(xx-x)/frames,dy=(yy-y)/frames;
                bool continuous=aligned && Math.Max(Math.Abs(dx),Math.Abs(dy))<=h/20;
                steady=continuous && Math.Abs(dx-vx)<=2 && Math.Abs(dy-vy)<=2;
                vx=continuous?dx:0;vy=continuous?dy:0;
                x=xx;y=yy;locked=true;break;
            }
        }
        // A marker is a map coordinate. Ground pixels scroll at a different
        // speed, so they cannot validate a pin or determine the camera offset.
        // Brief visual effects can cover the outlines. Hold near the last good
        // position for up to three captures, without recording a bad view.
        misses=locked?0:Math.Min(4,misses+1);
        aligned=locked || (aligned && misses<=3);
        if(locked)Remember(latest);
    }
    public string Add(int px,int py,byte[] pixels){
        if(!aligned||misses!=0)return "Find map first";
        int Reach(Slot s)=>Math.Max(Math.Abs(s.X+x-px),Math.Abs(s.Y+y-py));
        int i=slots.Count==0?-1:Enumerable.Range(0,slots.Count).MinBy(n=>Reach(slots[n]));
        if(i>=0 && Reach(slots[i])>MapPin.Radius(h))i=-1;
        if(i>=0){
            var tier=(CurrencyMode)(((int)slots[i].Tier+1)%3);
            slots[i]=slots[i] with {Tier=tier};
            return tier.ToString();
        }
        if(views.Count==0 && latest.Length<10)return "Open map";
        slots.Add(new(nextNumber++,px-x,py-y,x,y));Remember(latest,true);return "";
    }
}
