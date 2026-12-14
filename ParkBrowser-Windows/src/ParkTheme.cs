
using System.Drawing.Drawing2D;
namespace ParkBrowserWin;
public static class ParkTheme
{
    public static readonly Color Mist = Color.FromArgb(234,240,226);
    public static readonly Color Paper = Color.FromArgb(247,249,241);
    public static readonly Color Pine = Color.FromArgb(35,64,46);
    public static readonly Color PineDark = Color.FromArgb(24,44,34);
    public static readonly Color Moss = Color.FromArgb(91,140,90);
    public static readonly Color Leaf = Color.FromArgb(127,176,105);
    public static readonly Color Sand = Color.FromArgb(217,199,165);
    public static readonly Color Stone = Color.FromArgb(138,154,139);
    public static readonly Color Ink = Color.FromArgb(31,42,36);
    public static readonly Color Line = Color.FromArgb(214,224,203);
    public static readonly Color DarkPaper = Color.FromArgb(27,38,31);
    public static readonly Color DarkMist = Color.FromArgb(34,48,39);
    public static bool Dark;
    public static Color Bg => Dark ? DarkMist : Mist;
    public static Color Panel => Dark ? DarkPaper : Paper;
    public static Color Text => Dark ? Color.FromArgb(232,240,226) : Ink;
    public static Color Muted => Dark ? Color.FromArgb(165,180,168) : Stone;
    public static Font Ui(float s, FontStyle st=FontStyle.Regular) => new("Segoe UI", s, st, GraphicsUnit.Point);
}
public sealed class ParkLogo : Control
{
    public ParkLogo(){ Width=28; Height=28; }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
        using var b=new SolidBrush(ParkTheme.Pine);
        g.FillEllipse(b,1,1,26,26);
        // path
        using var p=new Pen(ParkTheme.Sand,2.2f);
        using var path=new GraphicsPath();
        path.AddBezier(8,22,11,16,17,14,20,7);
        g.DrawPath(p,path);
        // trees
        using var lb=new SolidBrush(ParkTheme.Leaf);
        g.FillEllipse(lb,6,5,7,7); g.FillEllipse(lb,16,4,8,8);
        base.OnPaint(e);
    }
}
public static class UiHelp
{
    public static Button FlatBtn(string text, Color fore, Color back, int size=11, EventHandler? h=null)
    {
        var b=new Button{Text=text, FlatStyle=FlatStyle.Flat, ForeColor=fore, BackColor=back, Font=ParkTheme.Ui(size), Cursor=Cursors.Hand, Width=34, Height=30, Margin=new Padding(2)};
        b.FlatAppearance.BorderSize=0; b.FlatAppearance.MouseOverBackColor=Color.FromArgb(20,91,140,90); b.FlatAppearance.MouseDownBackColor=Color.FromArgb(35,91,140,90);
        if(h!=null) b.Click+=h;
        return b;
    }
    public static void Round(Control c, int r=12)
    {
        c.Region=null;
        var path=new GraphicsPath(); int w=c.Width,h=c.Height;
        if(w<=0||h<=0) return;
        path.AddArc(0,0,r,r,180,90); path.AddArc(w-r,0,r,r,270,90); path.AddArc(w-r,h-r,r,r,0,90); path.AddArc(0,h-r,r,r,90,90); path.CloseFigure();
        c.Region=new Region(path);
    }
}
