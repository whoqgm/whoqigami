using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;

public static class Shapes
{
    public static GraphicsPath Round(RectangleF r,float radius)
    {
        float d=radius*2;var p=new GraphicsPath();
        p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
    }
}
public static class InkStyle
{
    public static void Drips(Graphics g,Rectangle r,float scale,bool panel)
    {
        g.SmoothingMode=SmoothingMode.AntiAlias;
        int count=panel?17:5;
        for(int i=0;i<count;i++)
        {
            float x=r.Left+r.Width*(0.07f+0.86f*(i+0.3f)/count);
            float length=(5+(i*17%13))*scale;
            float width=(i%3==0?4:2)*scale;
            using(var p=new GraphicsPath())
            {
                p.AddBezier(x-width,r.Bottom-2,x-width/2,r.Bottom+3*scale,x+width/3,r.Bottom+length*0.7f,x-width/2,r.Bottom+length);
                p.AddBezier(x-width/2,r.Bottom+length,x+width,r.Bottom+length*0.45f,x+width,r.Bottom+2*scale,x+width,r.Bottom-2);
                p.CloseFigure();using(var b=new SolidBrush(Color.FromArgb(panel?135:185,81,91,105)))g.FillPath(b,p);
            }
        }
    }
    public static void Scratches(Graphics g,Rectangle bounds)
    {
        using(var pen=new Pen(Color.FromArgb(65,195,202,210),0.8f))
        for(int i=0;i<23;i++)
        {
            float x=8+(bounds.Width-22)*(i/23f);
            float y=i%2==0?3:bounds.Height-4;
            g.DrawLine(pen,x,y,x+3+(i*7%12),y+(i%3-1)*2);
        }
    }
}
public sealed class ArtworkMark:Control
{
    readonly Image artwork;readonly float opacity;Bitmap scaledArtwork;
    public ArtworkMark(string resource,float alpha)
    {
        opacity=alpha;SetStyle(ControlStyles.Opaque|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        using(var stream=typeof(ArtworkMark).Assembly.GetManifestResourceStream(resource))
            if(stream!=null)using(var source=Image.FromStream(stream))artwork=new Bitmap(source);
    }
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void OnPaint(PaintEventArgs e)
    {
        ThemePaint.Background(this,e.Graphics);if(artwork==null)return;
        float scale=Math.Min(Width/(float)artwork.Width,Height/(float)artwork.Height);
        int w=(int)(artwork.Width*scale),h=(int)(artwork.Height*scale);
        if(w<1||h<1)return;
        if(scaledArtwork==null||scaledArtwork.Width!=w||scaledArtwork.Height!=h)
        {
            if(scaledArtwork!=null)scaledArtwork.Dispose();scaledArtwork=new Bitmap(w,h);
            using(var g=Graphics.FromImage(scaledArtwork))
            using(var attributes=new System.Drawing.Imaging.ImageAttributes())
            {
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                var matrix=new System.Drawing.Imaging.ColorMatrix();matrix.Matrix33=opacity;attributes.SetColorMatrix(matrix);
                g.DrawImage(artwork,new Rectangle(0,0,w,h),0,0,artwork.Width,artwork.Height,GraphicsUnit.Pixel,attributes);
            }
        }
        e.Graphics.DrawImageUnscaled(scaledArtwork,(Width-w)/2,(Height-h)/2);
    }
    protected override void Dispose(bool disposing){if(disposing){if(artwork!=null)artwork.Dispose();if(scaledArtwork!=null)scaledArtwork.Dispose();}base.Dispose(disposing);}
}
public static class ThemePaint
{
    public const TextFormatFlags TextFlags=TextFormatFlags.PreserveGraphicsClipping|TextFormatFlags.PreserveGraphicsTranslateTransform;
    public static void Background(Control c,Graphics g)
    {
        var window=c.Parent as MainWindow;
        if(window!=null)window.PaintBackdrop(g,c.Bounds);
        else using(var b=new SolidBrush(Color.FromArgb(10,14,21)))g.FillRectangle(b,c.ClientRectangle);
    }
    public static void Text(Graphics g,string text,Font font,RectangleF bounds,Color color,bool centered=false,bool right=false,bool glow=true)
    {
        var saved=g.Save();g.SetClip(bounds,CombineMode.Intersect);g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var format=new StringFormat{Alignment=centered?StringAlignment.Center:(right?StringAlignment.Far:StringAlignment.Near),LineAlignment=centered?StringAlignment.Center:StringAlignment.Near,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
        {
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using(var b=new SolidBrush(color))g.DrawString(text,font,b,bounds,format);
        }
        g.Restore(saved);
    }
}
public sealed class BackdropLabel:Label
{
    public bool Solid;
    public bool HeadingGlow;
    public BackdropLabel(){SetStyle(ControlStyles.Opaque|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);SetStyle(ControlStyles.SupportsTransparentBackColor,false);BackColor=Color.FromArgb(10,14,21);}
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Solid)using(var b=new SolidBrush(BackColor))e.Graphics.FillRectangle(b,ClientRectangle);else ThemePaint.Background(this,e.Graphics);
        if(HeadingGlow)
        {
            using(var path=new GraphicsPath())
            using(var format=new StringFormat{FormatFlags=StringFormatFlags.NoWrap})
            {
                path.AddString(Text,Font.FontFamily,(int)Font.Style,Font.SizeInPoints*e.Graphics.DpiY/72f,new RectangleF(2,2,Width-4,Height-4),format);
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                for(int width=6;width>=2;width-=2)
                    using(var pen=new Pen(Color.FromArgb(width==2?22:8,ForeColor),width){LineJoin=LineJoin.Round})e.Graphics.DrawPath(pen,path);
                using(var brush=new SolidBrush(ForeColor))e.Graphics.FillPath(brush,path);
            }
            return;
        }
        ThemePaint.Text(e.Graphics,Text,Font,new RectangleF(2,2,Width-4,Height-4),ForeColor,TextAlign==ContentAlignment.MiddleCenter,TextAlign==ContentAlignment.MiddleRight);
    }
}
public sealed class GridListView:ListView
{
    [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)]static extern int SetWindowTheme(IntPtr hwnd,string app,string id);
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);try{SetWindowTheme(Handle,"DarkMode_Explorer",null);}catch{}}
}
// Fully owner-drawn control: no native Button painting or transparent siblings.
public sealed class GlassButton:Control,IButtonControl
{
    public bool Primary;public bool Compact;public DialogResult DialogResult{get;set;}
    readonly Timer animation=new Timer{Interval=20};float hover;bool over,down;
    public GlassButton()
    {
        SetStyle(ControlStyles.Opaque|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable|ControlStyles.StandardClick,true);
        BackColor=Color.FromArgb(10,14,21);ForeColor=Color.FromArgb(239,244,251);AccessibleRole=AccessibleRole.PushButton;TabStop=true;Cursor=Cursors.Hand;
        animation.Tick+=delegate{float target=over&&Enabled?1:0;hover+=(target-hover)*0.25f;if(Math.Abs(target-hover)<0.02f){hover=target;animation.Stop();}Invalidate();};
    }
    public void PerformClick(){if(Enabled)OnClick(EventArgs.Empty);}
    public void NotifyDefault(bool value){Invalidate();}
    protected override void OnMouseEnter(EventArgs e){over=true;animation.Start();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){over=false;down=false;animation.Start();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left){down=true;Focus();Invalidate();}base.OnMouseDown(e);}
    protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Space||e.KeyCode==Keys.Enter){down=true;e.Handled=true;Invalidate();}base.OnKeyDown(e);}
    protected override void OnKeyUp(KeyEventArgs e){if(down&&(e.KeyCode==Keys.Space||e.KeyCode==Keys.Enter)){down=false;e.Handled=true;PerformClick();Invalidate();}base.OnKeyUp(e);}
    protected override void OnEnabledChanged(EventArgs e){Invalidate();base.OnEnabledChanged(e);}
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void OnPaint(PaintEventArgs e)
    {
        ThemePaint.Background(this,e.Graphics);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=Shapes.Round(new RectangleF(1,1,Width-3,Height-3),Compact?(Math.Min(Width,Height)-3)/2f:Math.Min(10,Height/4f)))
        {
            int a=Enabled?(Primary?208:185):175;
            var color=Primary?Color.FromArgb(a,63+(int)(hover*15),79+(int)(hover*16),101+(int)(hover*18)):Color.FromArgb(a,32+(int)(hover*15),42+(int)(hover*16),57+(int)(hover*18));
            if(down)color=Color.FromArgb(a,24,34,48);
            using(var b=new SolidBrush(color))g.FillPath(b,path);
            using(var p=new Pen(Color.FromArgb(Enabled?62+(int)(hover*50):32,190,210,237)))g.DrawPath(p,path);
            if(Focused&&ShowFocusCues)using(var p=new Pen(Color.FromArgb(130,217,231,249)))g.DrawPath(p,path);
        }
        if(!Compact)InkStyle.Scratches(g,ClientRectangle);
        ThemePaint.Text(g,Text,Font,new RectangleF(Compact?2:12,2,Width-(Compact?4:24),Height-4),Enabled?ForeColor:Color.FromArgb(150,163,181),true,false,Enabled);
    }
    protected override void Dispose(bool disposing){if(disposing)animation.Dispose();base.Dispose(disposing);}
}
public sealed class GlassSurface:Control
{
    public float LayoutScaleY=1;
    public GlassSurface(){SetStyle(ControlStyles.Opaque|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);BackColor=Color.FromArgb(10,14,21);}
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void OnPaint(PaintEventArgs e)
    {
        ThemePaint.Background(this,e.Graphics);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=Shapes.Round(new RectangleF(1,1,Width-3,Height-3),18)){using(var b=new SolidBrush(Color.FromArgb(245,16,23,33)))g.FillPath(b,path);using(var p=new Pen(Color.FromArgb(48,159,182,212)))g.DrawPath(p,path);}
        using(var p=new Pen(Color.FromArgb(30,166,190,220)))g.DrawLine(p,20,53*LayoutScaleY,Width-20,53*LayoutScaleY);
        var c=Color.FromArgb(183,198,218);
        InkStyle.Scratches(g,ClientRectangle);
        ThemePaint.Text(g,"ФАЙЛ / ПУТЬ",Font,new RectangleF(23,17*LayoutScaleY,Width*0.5f,30*LayoutScaleY),c);
        ThemePaint.Text(g,"СЕТОК",Font,new RectangleF(Width*0.58f,17*LayoutScaleY,Width*0.11f,30*LayoutScaleY),c);
        ThemePaint.Text(g,"НАЗВАНИЯ",Font,new RectangleF(Width*0.69f,17*LayoutScaleY,Width*0.29f,30*LayoutScaleY),c);
    }
}
public sealed class BrandMark:Control
{
    public BrandMark(){SetStyle(ControlStyles.Opaque|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);BackColor=Color.FromArgb(10,14,21);}
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void OnPaint(PaintEventArgs e){ThemePaint.Background(this,e.Graphics);using(var f=new Font("Segoe UI",Math.Max(9,19*Math.Min(Width/200f,Height/50f)),FontStyle.Bold))ThemePaint.Text(e.Graphics,"whoqigami",f,new RectangleF(10,4,Width-20,Height-8),Color.FromArgb(135,247,250,255),true);}
}





