using System.Drawing;
using System.Windows.Forms;
namespace ExileAssist;
internal sealed class TrayStyle:ToolStripProfessionalRenderer
{
    static readonly Color Panel=Color.FromArgb(16,20,23),Ink=Color.FromArgb(235,241,242),
        Accent=Color.FromArgb(112,228,187),Rule=Color.FromArgb(53,67,75);
    public TrayStyle(){RoundedEdges=false;}
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)=>e.Graphics.Clear(Panel);
    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
        using var pen=new Pen(Rule);
        e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
    }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
        if(!e.Item.Selected||!e.Item.Enabled)return;
        using var fill=new SolidBrush(Color.FromArgb(37,60,56));
        e.Graphics.FillRectangle(fill,3,0,e.Item.Width-6,e.Item.Height);
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
        var color=!e.Item.Enabled?(e.Item.Text?.StartsWith("Exile Assist")==true?Accent:Color.FromArgb(174,189,198)):e.Item.Selected?Accent:Ink;
        TextRenderer.DrawText(e.Graphics,e.Text,e.TextFont,e.TextRectangle,color,e.TextFormat|TextFormatFlags.NoPrefix);
    }
    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){
        e.ArrowColor=Ink;base.OnRenderArrow(e);
    }
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e){
        var r=e.ImageRectangle;
        using var brush=new SolidBrush(Accent);
        e.Graphics.FillEllipse(brush,r.Left+r.Width/4,r.Top+r.Height/4,r.Width/2,r.Height/2);
    }
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
        using var pen=new Pen(Rule);
        e.Graphics.DrawLine(pen,10,e.Item.Height/2,e.Item.Width-10,e.Item.Height/2);
    }
}
