namespace ExileAssist;

// Lock the target on key-down. Require positive evidence that F11 is still
// down at the threshold so a delayed timer cannot turn a tap into clear-all.
public sealed class PinPress
{
    public enum Result { None, Single, ClearAll }
    public const int HoldMs=1000;
    public bool Active {get;private set;}
    public int Number {get;private set;}
    long start;
    public void Begin(int number,long now){
        if(Active)return;
        Active=true;Number=number;start=now;
    }
    public void Cancel()=>Active=false;
    public Result Poll(long now,bool down,bool focused){
        if(!Active)return Result.None;
        if(!focused){Cancel();return Result.None;}
        if(down && now-start<HoldMs)return Result.None;
        Cancel();
        return down?Result.ClearAll:Result.Single;
    }
}
