using System;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Imaging;
namespace ExileAssist;

internal sealed class QuickMenu:Form
{
    readonly Renderer renderer;
    readonly GuideView guide;
    readonly Action<int> configure,appAction;
    public UpdatePhase Phase=>update.Phase;
    readonly Action changed,clear,updateAction;
    UpdateView update=new(Program.Running,UpdatePhase.Idle);
    public void ShowUpdate(UpdateView value)
    {
        update=value;
        SetPointer();
        Invalidate();
    }
    void SetPointer()=>Cursor=hover<0 || hover==7 && update.Busy?Cursors.Default:Cursors.Hand;
    int hover=-1;
    float factor=1;
    string league="",key="F9";
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams
    {
        get{var p=base.CreateParams;p.ExStyle|=0x08000080;return p;}
    }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0x21){m.Result=3;return;}
        base.WndProc(ref m);
    }
    public QuickMenu(Renderer r,Action change,Action dismiss,Action updateClick,GuideView v,Action<int> config,Action<int> appClick)
    {
        guide=v;configure=config;appAction=appClick;renderer=r;changed=change;clear=dismiss;updateAction=updateClick;
        StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;TopMost=true;AutoScaleMode=AutoScaleMode.None;
        DoubleBuffered=true;BackColor=Color.FromArgb(16,19,22);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        using var raw=renderer.Panel(factor,guide,league,key,update,hover);
        using var bmp=new Bitmap(raw.Width,raw.Height,raw.RowBytes,PixelFormat.Format32bppPArgb,raw.GetPixels());
        e.Graphics.DrawImageUnscaled(bmp,0,0);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        int next=guide.Hit(e.X/factor,e.Y/factor);
        if(next==hover)return;
        hover=next;SetPointer();Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();}
    protected override void OnMouseClick(MouseEventArgs e)
    {
        if(e.Button!=MouseButtons.Left)return;
        int id=guide.Hit(e.X/factor,e.Y/factor);
        if(id<0)return;
        if(id==7){if(!update.Busy)updateAction();return;}
        if(id==6){clear();return;}
        if(id==31||id==33){configure(id);return;}
        if(id>=110){appAction(id);return;}
        if(id>=20 && id<=24){guide.Click(id);hover=-1;Invalidate();return;}
        if(id>=20)guide.Click(id);
        else renderer.Choose(id,(ModifierKeys & Keys.Shift)!=0);
        changed();Invalidate();
    }
    public void SetSource(string name,string scan){
        league=name;key=scan;hover=-1;SetPointer();Invalidate();
    }
    public bool UnderPointer=>Visible && Bounds.Contains(System.Windows.Forms.Cursor.Position);
    public void Present(Target t,string name,string scan)
    {
        league=name;key=scan;hover=-1;
        factor=Math.Clamp(Math.Min(t.Width/1280f,t.Height/1080f)*.92f,.65f,2f);
        int w=(int)Math.Round(Renderer.MenuWidth*factor),h=(int)Math.Round(Renderer.MenuHeight*factor);
        Bounds=new Rectangle(t.Left+(t.Width-w)/2,t.Top+(t.Height-h)/2,w,h);
        Show();Invalidate();
    }
}
