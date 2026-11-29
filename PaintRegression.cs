using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

public static class PaintRegression
{
    static Bitmap Render(Control control, int dx, int dy, bool repaintOnly=false)
    {
        var bitmap = new Bitmap(control.Width+70,control.Height+70);
        using(var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Magenta);
            graphics.TranslateTransform(dx,dy);
            graphics.SetClip(control.ClientRectangle);
            var args = new PaintEventArgs(graphics,control.ClientRectangle);
            if(!repaintOnly) control.GetType().GetMethod("OnPaintBackground",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(control,new object[]{args});
            control.GetType().GetMethod("OnPaint",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(control,new object[]{args});
        }
        return bitmap;
    }
    [STAThread]
    public static int Main()
    {
        Application.EnableVisualStyles();
        using(var window = new MainWindow(new string[0]))
        {
            window.Show(); Application.DoEvents();
            int failed=0;
            foreach(var control in window.Controls.Cast<Control>().Where(c=>c is GlassButton || c is GlassSurface || c is Label || c is ArtworkMark))
            {
                using(var normal=Render(control,0,0))
                using(var shifted=Render(control,27,23))
                using(var repainted=Render(control,0,0,true))
                {
                    int different=0;
                    for(int y=0;y<control.Height;y++)for(int x=0;x<control.Width;x++)
                        if(normal.GetPixel(x,y)!=shifted.GetPixel(x+27,y+23)||normal.GetPixel(x,y)!=repainted.GetPixel(x,y)) different++;
                    Console.WriteLine((different==0?"PASS ":"FAIL ")+control.GetType().Name+" / "+control.Text.Replace('\n',' ')+" / mismatched pixels: "+different);
                    if(different!=0)failed++;
                }
            }
            window.ClientSize=new Size(1000,740);window.Refresh();Application.DoEvents();
            window.ClientSize=new Size(940,690);window.Refresh();Application.DoEvents();
            window.Close();
            return failed==0?0:1;
        }
    }
}

