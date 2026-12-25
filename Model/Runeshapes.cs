namespace ExileAssist;

// One recipe row on the Runeshape list: where its rune symbols are and which slots carry over.
public sealed record RuneRow(Area[] Tiles,bool[] Gold,string[] Runes,float Strip);
public static class Runeshapes
{
    static readonly Dictionary<string,string[][]> Recipes=Load();
    static Dictionary<string,string[][]> Load()
    {
        using var data=typeof(Runeshapes).Assembly.GetManifestResourceStream("Runeshapes.tsv")??throw new InvalidDataException("Recipes unavailable");
        using var reader=new StreamReader(data);
        return reader.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries).Select(l=>l.TrimEnd('\r').Split('\t'))
            .GroupBy(p=>Key(p[0]),p=>p[1].Split(' ')).ToDictionary(g=>g.Key,g=>g.ToArray());
    }
    static string Key(string label)=>Book.Clean(label).Replace(" ","");
    public static string[][]? Find(string text)
    {
        var part=Rewards.Split(text);
        return Recipes.GetValueOrDefault(Key(part is var (name,qty)?qty+"x"+name:text));
    }
    // 0 is not worth carrying. Order follows the Grand Expedition rune tier list.
    public static (int rank,string label) Tier(string rune)=>rune switch{
        "Opulent"=>(4,"SS"),
        "Power" or "Bond" or "Death" or "Time"=>(3,"S"),
        "Rebirth"=>(2,"A"),
        "Oath"=>(1,"SIT"),
        _=>(0,"LOW")};
    public static int Rank(RuneRow row)=>row.Runes.Where((_,i)=>row.Gold[i]).Max(r=>Tier(r).rank);

    // Symbols are framed squares at a fixed pitch. Fit that comb to the frame lines of the row,
    // either beside the reward name or on the line above it. The longest recipe that fits wins,
    // because a short comb also fits the start of a longer row. Look at the line above only when
    // the row itself has no symbols, or a one-line list would read the previous recipe.
    // Last, the strip can be a guess at a whole two-line card that blends into the parchment.
    public static RuneRow? Read(Frame f,Area strip,string[][] recipes)
    {
        int x0=(int)strip.X-4;
        foreach(var (h,lifts) in new (float,float[])[]{(strip.H,[0,-.04f,.04f]),(strip.H,[.86f,.9f,.94f,.98f]),
            (strip.H*.47f,[.36f,.4f,.44f,.48f,.52f,.56f,.6f,.64f,.68f])})
        foreach(var recipe in recipes.OrderByDescending(r=>r.Length))
        {
            float best=0,bx=0,by=0,bp=0;
            foreach(float lift in lifts)
            for(float p=h*.92f;p<=h*1.32f;p+=.25f)
            {
                float mid=strip.MidY-lift*p,size=p*.833f;
                if(mid-size/2<4 || mid+size/2>f.H-4)continue;
                var line=Lines(f,x0,(int)Math.Min(f.W,strip.X+p*(recipe.Length+.5f)),mid,p);
                for(float x=strip.X-2;x<strip.X+p*.45f;x+=.5f)
                {
                    float score=1;
                    for(int i=0;i<recipe.Length && score>best;i++)
                        score=Math.Min(score,Math.Min(At(line,x+i*p-x0),At(line,x+i*p+size-x0)));
                    if(score>best){best=score;bx=x;by=mid;bp=p;}
                }
            }
            if(best<.6f)continue;
            float side=bp*.833f;
            var tiles=recipe.Select((_,i)=>new Area(bx+i*bp,by-side/2,side,side)).ToArray();
            var amount=tiles.Select(t=>GoldEdge(f,t)).ToArray();
            // Ordinary slots measure zero. Leave the row open when a slot is in between.
            bool clear=!amount.Any(a=>a is >.06f and <.2f);
            return new(tiles,amount.Select(a=>clear && a>=.2f).ToArray(),recipe,strip.MidY);
        }
        return null;
    }
    // The gold slots belong to the Remnant, so every row must agree. Recipes can be shorter
    // than the Remnant, so compare only the slots that both rows have.
    // Rows without a clear reading take the slots and columns of the others, if most rows are clear.
    public static List<RuneRow> Agree(List<RuneRow> rows)
    {
        var clear=rows.Where(r=>r.Gold.Any(g=>g)).ToArray();
        if(clear.Length==0 || clear.Any(a=>clear.Any(b=>a.Gold.Zip(b.Gold).Any(p=>p.First!=p.Second))))return [];
        bool Slot(int i)=>clear.Any(r=>i<r.Gold.Length && r.Gold[i]);
        var open=rows.Except(clear).Where(r=>r.Tiles.Where((_,i)=>Slot(i)).Any()).ToArray();
        if(open.Length>=clear.Length)return [];
        var guide=clear.OrderBy(r=>r.Tiles[1].X-r.Tiles[0].X).ElementAt(clear.Length/2).Tiles;
        float pitch=guide[1].X-guide[0].X;
        return [..clear,..open.Select(r=>r with{Gold=r.Gold.Select((_,i)=>Slot(i)).ToArray(),
            Tiles=r.Tiles.Select((t,i)=>new Area(guide[0].X+i*pitch,t.MidY-guide[0].H/2,guide[0].W,guide[0].H)).ToArray()})];
    }

    static float At(float[] line,float x)
    {
        int i=(int)MathF.Round(x);float max=0;
        for(int k=i-1;k<=i+1;k++)if(k>=0 && k<line.Length)max=Math.Max(max,line[k]);
        return max;
    }
    // Share of the height where a column is darker than the paper on both sides of it.
    static float[] Lines(Frame f,int x0,int x1,float mid,float pitch)
    {
        int reach=Math.Max(2,(int)MathF.Round(pitch*.055f));
        int top=(int)(mid-pitch*.36f),bottom=(int)(mid+pitch*.36f);
        var line=new float[Math.Max(0,x1-x0)];
        for(int n=0;n<line.Length;n++)
        {
            int x=x0+n,dark=0;
            if(x<reach || x>=f.W-reach)continue;
            for(int y=top;y<bottom;y++)
                if(f.Light(x,y)+14<Math.Min(f.Light(x-reach,y),f.Light(x+reach,y)))dark++;
            line[n]=dark/(float)Math.Max(1,bottom-top);
        }
        return line;
    }
    static bool Golden(Frame f,int x,int y)
    {
        if(x<0||y<0||x>=f.W||y>=f.H)return false;
        int i=(y*f.W+x)*4;
        int b=f.Pixels[i],g=f.Pixels[i+1],r=f.Pixels[i+2];
        return r>140 && r>=g && g>b && (r-b)>r*.46f && (g-b)>(r-b)*.5f;
    }
    // Weakest of the left, right and bottom sides. The top has the crown and row edge.
    static float GoldEdge(Frame f,Area t)
    {
        int depth=Math.Max(3,(int)MathF.Round(t.W*.13f));
        int from=(int)(t.W*.1f),to=(int)(t.W*.9f);
        int left=0,right=0,bottom=0;
        for(int n=from;n<to;n++)
        {
            bool l=false,r=false,d=false;
            for(int k=-1;k<=depth;k++)
            {
                l|=Golden(f,(int)t.X-k,(int)t.Y+n);
                r|=Golden(f,(int)t.Right+k,(int)t.Y+n);
                d|=Golden(f,(int)t.X+n,(int)t.Bottom+k);
            }
            if(l)left++;if(r)right++;if(d)bottom++;
        }
        return Math.Min(left,Math.Min(right,bottom))/(float)(to-from);
    }
}
