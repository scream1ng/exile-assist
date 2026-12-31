namespace ExileAssist;

public readonly record struct Area(float X, float Y, float W, float H)
{
    public float Right => X + W;
    public float Bottom => Y + H;
    public float MidY => Y + H/2;
    public bool Has(float x,float y) => x>=X && y>=Y && x<Right && y<Bottom;
    public bool Overlaps(Area b) => X < b.Right && Right > b.X && Y < b.Bottom && Bottom > b.Y;
}
public readonly record struct Target(nint Window, int Left, int Top, int Width, int Height);
public sealed class Session
{
    public const int VisibleMs=12000;
    public const int F9=0x78;
    public const int Escape=0x1b;
    public Target? Foreground { get;private set; }
    public bool Visible { get;private set; }
    public bool ScanActive { get;private set; }
    public int Key { get;private set; }=F9;
    private long deadline;
    public string KeyName => "F"+(Key-0x6f);
    public static bool Valid(int w,int h) => w>=640 && h>=360 && w<=8192 && h<=4320 && (long)w*h<=25_000_000;
    public static bool GameTitle(string? title) =>
        string.Equals(title?.Trim(),"Path of Exile 2",StringComparison.OrdinalIgnoreCase);
    public void Focus(Target? active,long now)
    {
        if(active is Target t && (t.Window==0 || !Valid(t.Width,t.Height)))active=null;
        if(active!=Foreground || now>=deadline) Dismiss();
        Foreground=active;
    }
    public void Configure(int key)
    {
        if(key is not (F9 or 0x76 or 0x79)) throw new ArgumentOutOfRangeException();
        Dismiss();
        Key=key;
    }
    public bool Press(int vk,long now)
    {
        if(vk==Escape && Visible) { Dismiss(); return true; }
        if(vk!=Key || Foreground is not Target target) return false;
        if(ScanActive){Dismiss();return true;}
        ScanActive=true;
        ShowNotice(now);
        return true;
    }
    // Showing a message extends a scan but cannot start one.
    public void ShowNotice(long now)
    {
        if(Foreground==null)return;
        Visible=true;
        deadline=now+VisibleMs;
    }
    public void Dismiss() { Visible=ScanActive=false; }
}

// Ties the native registration to focus. A failed registration is retried on
// a new focus event or an explicit change, never on every frame.
public sealed class Binding(Func<int,bool> bind,Action release)
{
    private int desired;
    public int Active { get;private set; }
    public bool Failed => desired!=0 && Active==0;
    public void Want(int key)
    {
        if(desired==key) return;
        if(Active!=0) release();
        Active=0;
        desired=key;
        if(key!=0 && bind(key)) Active=key;
    }
}
