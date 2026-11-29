using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("Grid Merger by whoqgm")]
[assembly: AssemblyVersion("1.11.2.0")]
[assembly: AssemblyCompany("whoqigami")]

public sealed class GridFile
{
    public string Path;
    public Dictionary<string, object> Root;
    public object[] Configs;
}

public static class GridCore
{
    public static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024, RecursionLimit = 512 }; }
    public static GridFile Load(string path)
    {
        if (new FileInfo(path).Length > 64 * 1024 * 1024) throw new Exception("Файл больше 64 МБ.");
        Dictionary<string, object> root;
        try { root = Json().DeserializeObject(File.ReadAllText(path, new UTF8Encoding(false, true))) as Dictionary<string, object>; }
        catch (Exception e) { throw new Exception("Не удалось прочитать JSON: " + e.Message); }
        if (root == null || !root.ContainsKey("version") || !(root["version"] is int) || (int)root["version"] != 3)
            throw new Exception("Нужен hero_grid_config.json версии 3.");
        object raw;
        if (!root.TryGetValue("configs", out raw) || !(raw is object[])) throw new Exception("В файле нет массива configs.");
        var configs = (object[])raw;
        foreach (object item in configs)
        {
            var grid = item as Dictionary<string, object>;
            if (grid == null || !grid.ContainsKey("config_name") || !(grid["config_name"] is string) || !grid.ContainsKey("categories") || !(grid["categories"] is object[]))
                throw new Exception("У сетки отсутствует config_name или массив categories.");
            foreach (object catItem in (object[])grid["categories"])
            {
                var cat = catItem as Dictionary<string, object>;
                if (cat == null || !cat.ContainsKey("category_name") || !(cat["category_name"] is string) || !cat.ContainsKey("hero_ids") || !(cat["hero_ids"] is object[]))
                    throw new Exception("Повреждена категория в сетке «" + grid["config_name"] + "».");
                foreach (string key in new[] { "x_position", "y_position", "width", "height" })
                {
                    object val;
                    if (!cat.TryGetValue(key, out val) || !(val is int || val is long || val is decimal || val is double))
                        throw new Exception("Некорректное поле " + key + " в сетке «" + grid["config_name"] + "».");
                }
                foreach (object id in (object[])cat["hero_ids"])
                    if (!(id is int)) throw new Exception("В hero_ids должны быть целые номера героев.");
            }
        }
        return new GridFile { Path = System.IO.Path.GetFullPath(path), Root = root, Configs = configs };
    }

    public static string Merge(IEnumerable<GridFile> files, out int count, out int renamed)
    {
        var all = files.ToList();
        if (all.Count == 0) throw new Exception("Сначала добавьте файлы.");
        var root = new Dictionary<string, object>(all[0].Root);
        var grids = new List<object>();
        var reserved = new HashSet<string>(all.SelectMany(f => f.Configs).Select(c => (string)((Dictionary<string, object>)c)["config_name"]), StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        renamed = 0;
        foreach (var file in all)
        {
            foreach (var kv in file.Root)
            {
                if (kv.Key == "configs") continue;
                if (root.ContainsKey(kv.Key) && Json().Serialize(root[kv.Key]) != Json().Serialize(kv.Value))
                    throw new Exception("Различаются служебные поля «" + kv.Key + "». Эти файлы нельзя безопасно объединить.");
                root[kv.Key] = kv.Value;
            }
            foreach (object raw in file.Configs)
            {
                var grid = new Dictionary<string, object>((Dictionary<string, object>)raw);
                string original = (string)grid["config_name"], name = original;
                if (!used.Add(name))
                {
                    int suffix = 2;
                    do { name = original + " (" + suffix++ + ")"; } while (used.Contains(name) || reserved.Contains(name));
                    used.Add(name); grid["config_name"] = name; renamed++;
                }
                grids.Add(grid);
            }
        }
        count = grids.Count;
        if (count == 0) throw new Exception("В добавленных файлах нет сеток.");
        root["configs"] = grids;
        return FormatJson(Json().Serialize(root));
    }

    // Format serialized JSON without reparsing numbers or changing string escapes.
    public static string FormatJson(string compact)
    {
        var output=new StringBuilder(compact.Length+1024);
        int depth=0;bool quoted=false,escaped=false,lineStart=true;
        Action<char> write=delegate(char c){if(lineStart){output.Append(' ',depth*4);lineStart=false;}output.Append(c);};
        Action newline=delegate{if(!lineStart){output.Append("\r\n");lineStart=true;}};
        for(int i=0;i<compact.Length;i++)
        {
            char c=compact[i];
            if(quoted)
            {
                write(c);
                if(escaped)escaped=false;else if(c=='\\')escaped=true;else if(c=='"')quoted=false;
                continue;
            }
            if(char.IsWhiteSpace(c))continue;
            if(c=='"'){quoted=true;write(c);}
            else if(c=='{'||c=='['){write(c);depth++;newline();}
            else if(c=='}'||c==']'){newline();depth--;write(c);}
            else if(c==','){write(c);newline();}
            else if(c==':')
            {
                write(c);int next=i+1;while(next<compact.Length&&char.IsWhiteSpace(compact[next]))next++;
                if(next<compact.Length&&(compact[next]=='['||compact[next]=='{'))newline();else write(' ');
            }
            else write(c);
        }
        newline();return output.ToString();
    }

    public static string Save(string path, string json, IEnumerable<string> sources)
    {
        path = System.IO.Path.GetFullPath(path);
        if (sources.Any(p => string.Equals(System.IO.Path.GetFullPath(p), path, StringComparison.OrdinalIgnoreCase)))
            throw new Exception("Выберите другой путь: исходные файлы нельзя перезаписывать.");
        string temp = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), ".grid-" + Guid.NewGuid().ToString("N") + ".tmp");
        string backup = null;
        try
        {
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                backup = path + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".bak";
                File.Replace(temp, path, backup);
            }
            else File.Move(temp, path);
            return backup;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

public sealed class MainWindow : Form
{
    readonly List<GridFile> files = new List<GridFile>();
    readonly GridListView list = new GridListView();
    readonly Label count = new BackdropLabel();
    readonly Label status = new BackdropLabel();
    readonly Label empty = new BackdropLabel();
    readonly GlassButton merge;
    readonly GlassSurface surface = new GlassSurface();
    readonly Color muted = Color.FromArgb(183, 195, 211);
    Image backdrop;
    Bitmap backdropCache;
    readonly Dictionary<Control, Rectangle> layoutBounds = new Dictionary<Control, Rectangle>();
    readonly Dictionary<Control, Font> layoutFonts = new Dictionary<Control, Font>();
    bool layoutReady;
    bool resizing, resizePending;
    readonly Timer resizeTimer=new Timer{Interval=50};
    protected override void OnResizeBegin(EventArgs e){resizing=true;resizeTimer.Start();base.OnResizeBegin(e);}
    protected override void OnResizeEnd(EventArgs e){resizeTimer.Stop();resizing=false;resizePending=false;ApplyLayout();base.OnResizeEnd(e);}
    void ShowHelp()
    {
        MessageBox.Show(this,
            "1. Нажмите «Добавить файлы» и выберите несколько hero_grid_config.json. Можно перетащить их в окно.\n\n"+
            "2. Проверьте список. «Убрать выбранные» или Delete удаляет выделенные файлы из списка; «Очистить» очищает весь список.\n\n"+
            "3. Нажмите «Объединить и сохранить» и выберите новый файл. Исходные файлы нельзя перезаписать.\n\n"+
            "Все сетки, категории, рисунки, координаты и герои сохраняются. Одинаковые названия получают номера.\n\n"+
            "4. Для использования результата закройте Dota 2, сделайте копию текущего hero_grid_config.json игры и замените его сохранённым файлом.\n\n"+
            "Окно можно уменьшать за края — интерфейс подстроится.",
            "whoqigami • как пользоваться",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
    public MainWindow(string[] args)
    {
        Text = "Grid Merger by whoqgm";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ClientSize = new Size(1020, 740); MinimumSize = new Size(880, 580);
        StartPosition = FormStartPosition.CenterScreen; BackColor = Color.FromArgb(10, 14, 21);
        ForeColor = Color.White; Font = new Font("Segoe UI", 12); AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true; AllowDrop = true;
        resizeTimer.Tick+=delegate{if(resizePending){resizePending=false;ApplyLayout();}};
        using(var stream=typeof(MainWindow).Assembly.GetManifestResourceStream("background.png"))
            if(stream!=null) using(var loaded=Image.FromStream(stream)) backdrop=new Bitmap(loaded);
        var brand = new ArtworkMark("brand.png",0.70f);brand.SetBounds(654,64,334,86);brand.AccessibleName="whoqigami";Controls.Add(brand);
        LabelAt("DOTA 2  /  HERO GRIDS   •   v1.11.2", 34, 26, 550, 30, 10, muted);
        var heading=LabelAt("Объединение сеток",32,65,560,48,24,Color.FromArgb(243,247,252));
        heading.Font=new Font("Segoe UI",24,FontStyle.Bold);((BackdropLabel)heading).HeadingGlow=true;
        LabelAt("Ваши подборки героев — в одном файле для Dota 2.", 34, 118, 590, 32, 12.5f, muted);
        var add = ButtonAt("+   Добавить файлы", 32, 166, 216, false);add.Click += delegate { PickFiles(); };
        var remove = ButtonAt("Убрать выбранные", 260, 166, 208, false);remove.Click += delegate {
            foreach(ListViewItem item in list.SelectedItems) files.Remove((GridFile)item.Tag); RefreshList();
        };
        var clear = ButtonAt("Очистить",480,166,132,false);clear.Click += delegate { files.Clear();RefreshList(); };
        count.SetBounds(704,174,282,30);count.TextAlign=ContentAlignment.MiddleRight;
        count.Anchor=AnchorStyles.Top|AnchorStyles.Right;count.ForeColor=muted;Controls.Add(count);
        surface.SetBounds(32,230,956,350);surface.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        surface.Font=new Font("Segoe UI",10.5f,FontStyle.Bold);Controls.Add(surface);surface.SendToBack();
        list.SetBounds(16,56,924,278);list.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        list.View=View.Details;list.HeaderStyle=ColumnHeaderStyle.None;list.FullRowSelect=true;list.HideSelection=false;list.MultiSelect=true;
        list.BackColor=Color.FromArgb(17,24,34);list.ForeColor=Color.FromArgb(224,232,243);list.BorderStyle=BorderStyle.None;
        list.Font=new Font("Segoe UI",11,FontStyle.Regular);
        list.Columns.Add("Файл / путь",484);list.Columns.Add("Сеток",95);list.Columns.Add("Названия",245);
        var rowHeight = new ImageList { ImageSize = new Size(1,36), ColorDepth=ColorDepth.Depth32Bit };list.SmallImageList=rowHeight;
        list.Disposed += delegate {rowHeight.Dispose();};list.OwnerDraw=true;
        list.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e) {e.DrawDefault=true;};
        list.DrawItem += delegate(object s,DrawListViewItemEventArgs e) {if(list.View!=View.Details)e.DrawDefault=true;};
        list.DrawSubItem += delegate(object s,DrawListViewSubItemEventArgs e) {
            Color bg=e.Item.Selected?Color.FromArgb(43,59,80):list.BackColor;
            using(var brush=new SolidBrush(bg))e.Graphics.FillRectangle(brush,e.Bounds);
            var bounds=new Rectangle(e.Bounds.X+8,e.Bounds.Y,e.Bounds.Width-16,e.Bounds.Height);
            float top=Math.Max(0,(bounds.Height-list.Font.GetHeight(e.Graphics))/2);
            ThemePaint.Text(e.Graphics,e.SubItem.Text,list.Font,new RectangleF(bounds.X,bounds.Y+top,bounds.Width,bounds.Height-top),list.ForeColor);
        };
        list.Resize += delegate { FitColumns(); };
        surface.Controls.Add(list);list.BringToFront();
        list.KeyDown += delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Delete)remove.PerformClick();};
        empty.SetBounds(58,137,840,90);empty.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
        empty.Text="Перетащите JSON-файлы сюда\nили нажмите «Добавить файлы»";empty.TextAlign=ContentAlignment.MiddleCenter;
        empty.Font=new Font("Segoe UI",14);empty.BackColor=list.BackColor;empty.ForeColor=muted;((BackdropLabel)empty).Solid=true;surface.Controls.Add(empty);
        var tip=LabelAt("Рисунки сохраняются. Одинаковые названия получают номера.",34,598,952,36,11,muted);
        tip.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        merge=ButtonAt("Объединить и сохранить",32,658,320,true);merge.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
        merge.Click+=delegate{Export();};
        status.SetBounds(408,658,576,66);status.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        status.ForeColor=muted;Controls.Add(status);
        DragEventHandler enter=delegate(object s,DragEventArgs e){if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
        DragEventHandler drop=delegate(object s,DragEventArgs e){AddFiles((string[])e.Data.GetData(DataFormats.FileDrop));};
        DragEnter+=enter;DragDrop+=drop;
        foreach(Control c in new Control[]{list,empty,surface}){c.AllowDrop=true;c.DragEnter+=enter;c.DragDrop+=drop;}
        var help=ButtonAt("i",944,20,40,false);help.Height=40;help.Compact=true;help.AccessibleName="Как пользоваться";help.Click+=delegate{ShowHelp();};
        var update=ButtonAt("Обновления",714,20,210,false);update.Height=40;update.Compact=true;update.Click+=delegate{CheckForUpdates(true);};
        CaptureLayout(this); layoutReady=true; ClientSize=new Size(920,660); ApplyLayout();
        RefreshList();Shown+=delegate{if(args.Length>0)AddFiles(args);};
    }
    public void CheckForUpdates(bool manual){AppUpdater.Check(this,manual,delegate{return files.Select(f=>f.Path).ToArray();});}
    public void RestoreSourceFiles(string[] paths){AddFiles(paths);}
    void CaptureLayout(Control parent)
    {
        foreach(Control c in parent.Controls)
        {
            c.Anchor=AnchorStyles.Top|AnchorStyles.Left;
            layoutBounds[c]=c.Bounds;
            layoutFonts[c]=(Font)c.Font.Clone();
            CaptureLayout(c);
        }
    }
    void ApplyLayout()
    {
        if(!layoutReady || WindowState==FormWindowState.Minimized) return;
        float sx=ClientSize.Width/1020f, sy=ClientSize.Height/740f;
        float scale=Math.Min(sx,sy);
        SuspendLayout(); surface.SuspendLayout();
        foreach(var entry in layoutBounds)
        {
            Control c=entry.Key; Rectangle r=entry.Value;
            c.SetBounds((int)Math.Round(r.X*sx),(int)Math.Round(r.Y*sy),(int)Math.Round(r.Width*sx),(int)Math.Round(r.Height*sy));
            Font original=layoutFonts[c]; float size=Math.Max(11f,(float)Math.Round(original.Size*scale*2)/2);
            if(Math.Abs(c.Font.Size-size)>0.05f)
            {
                Font previous=c.Font;
                c.Font=new Font(original.FontFamily,size,original.Style);
                if(ownedFonts.Contains(previous)){ownedFonts.Remove(previous);previous.Dispose();}
                ownedFonts.Add(c.Font);
            }
        }
        surface.LayoutScaleY=sy;
        if(list.SmallImageList!=null){var rowSize=new Size(1,Math.Max(20,(int)(36*scale)));if(list.SmallImageList.ImageSize!=rowSize)list.SmallImageList.ImageSize=rowSize;}

        FitColumns();
        surface.ResumeLayout(false); ResumeLayout(false); Invalidate(true);
    }
    void FitColumns()
    {
        if(list.Columns.Count!=3)return;
        int w=Math.Max(100,list.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-4);
        list.Columns[0].Width=(int)(w*0.58);
        list.Columns[1].Width=(int)(w*0.115);
        list.Columns[2].Width=w-list.Columns[0].Width-list.Columns[1].Width;
    }
    readonly HashSet<Font> ownedFonts = new HashSet<Font>();
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        PaintBackdrop(e.Graphics, ClientRectangle);
    }
    public void PaintBackdrop(Graphics graphics, Rectangle source)
    {
        if(ClientSize.Width<=0||ClientSize.Height<=0) return;
        if(backdropCache==null||(!resizing&&backdropCache.Size!=ClientSize))
        {
            if(backdropCache!=null)backdropCache.Dispose();
            backdropCache=new Bitmap(ClientSize.Width,ClientSize.Height);
            using(var g=Graphics.FromImage(backdropCache))
            {
                g.Clear(BackColor);
                if(backdrop!=null)
                {
                    float scale=Math.Max((float)ClientSize.Width/backdrop.Width,(float)ClientSize.Height/backdrop.Height);
                    float w=backdrop.Width*scale,h=backdrop.Height*scale;
                    g.DrawImage(backdrop,(ClientSize.Width-w)/2,(ClientSize.Height-h)/2,w,h);
                    using(var overlay=new SolidBrush(Color.FromArgb(35,7,11,18)))g.FillRectangle(overlay,ClientRectangle);
                }
            }
        }
        if(resizing)using(var fill=new SolidBrush(BackColor))graphics.FillRectangle(fill,0,0,source.Width,source.Height);
        graphics.DrawImageUnscaled(backdropCache,-source.X,-source.Y);
        var state=graphics.Save();graphics.TranslateTransform(-source.X,-source.Y);
        foreach(Control control in Controls)
            if((control is GlassButton && !((GlassButton)control).Compact) || control is GlassSurface)
                InkStyle.Drips(graphics,control.Bounds,ClientSize.Height/740f,control is GlassSurface);
        graphics.Restore(state);
    }
    protected override void OnResize(EventArgs e){base.OnResize(e);if(resizing){resizePending=true;return;}ApplyLayout();}
    protected override void Dispose(bool disposing){if(disposing){resizeTimer.Dispose();if(backdrop!=null){backdrop.Dispose();backdrop=null;}if(backdropCache!=null){backdropCache.Dispose();backdropCache=null;}}base.Dispose(disposing);if(disposing){foreach(var font in ownedFonts)font.Dispose();ownedFonts.Clear();foreach(var font in layoutFonts.Values)font.Dispose();layoutFonts.Clear();}}
    Label LabelAt(string text,int x,int y,int w,int h,float size,Color color)
    {
        var label=new BackdropLabel{Text=text,Font=new Font("Segoe UI",size),ForeColor=color};
        label.SetBounds(x,y,w,h);Controls.Add(label);return label;
    }
    GlassButton ButtonAt(string text,int x,int y,int width,bool primary)
    {
        var b=new GlassButton{Text=text,Primary=primary,Font=new Font("Segoe UI",11,FontStyle.Bold)};
        b.SetBounds(x,y,width,44);Controls.Add(b);return b;
    }
    void PickFiles()
    {
        using (var dialog = new OpenFileDialog { Title = "Добавьте файлы сеток", Filter = "Сетки Dota 2 (*.json)|*.json", Multiselect = true })
            if (dialog.ShowDialog(this) == DialogResult.OK) AddFiles(dialog.FileNames);
    }
    void AddFiles(string[] paths)
    {
        var errors = new List<string>();
        foreach (string path in paths)
        {
            try
            {
                string full = Path.GetFullPath(path);
                if (files.Any(f => string.Equals(f.Path, full, StringComparison.OrdinalIgnoreCase))) continue;
                files.Add(GridCore.Load(full));
            }
            catch (Exception e) { errors.Add(Path.GetFileName(path) + ": " + e.Message); }
        }
        RefreshList();
        if (errors.Count > 0) MessageBox.Show(this, string.Join("\n\n", errors.Take(8)) + (errors.Count > 8 ? "\nИ ещё ошибок: " + (errors.Count - 8) : ""), "Эти файлы не добавлены", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
    void RefreshList()
    {
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var file in files)
        {
            var item = new ListViewItem(Path.GetFileName(file.Path) + "    ·    " + Path.GetDirectoryName(file.Path)) { Tag = file, ToolTipText = file.Path };
            item.SubItems.Add(file.Configs.Length.ToString());
            item.SubItems.Add(string.Join(", ", file.Configs.Select(c => (string)((Dictionary<string, object>)c)["config_name"])));
            list.Items.Add(item);
        }
        list.EndUpdate();
        FitColumns();
        list.BringToFront();list.Invalidate();
        empty.Visible=false;
        count.Text = "Файлов: " + files.Count + "  /  Сеток: " + files.Sum(f => f.Configs.Length);
        merge.Enabled = files.Sum(f => f.Configs.Length) > 0;
        status.Text = files.Count == 0 ? "Добавьте файлы или перетащите их в окно." : "Исходники останутся на месте.\nРезультат сохранится отдельным файлом.";
    }
    void Export()
    {
        try
        {
            // Re-read the sources so external edits or deletion cannot silently export stale data.
            var fresh = files.Select(f => GridCore.Load(f.Path)).ToList();
            int total, renamed;
            string json = GridCore.Merge(fresh, out total, out renamed);
            using (var dialog = new SaveFileDialog { Title = "Куда сохранить объединённые сетки?", Filter = "Сетки Dota 2 (*.json)|*.json", FileName = "hero_grid_config.json", DefaultExt = "json", AddExtension = true, OverwritePrompt = true })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string backup = GridCore.Save(dialog.FileName, json, files.Select(f => f.Path));
                status.Text = "Готово! Сохранено сеток: " + total;
                MessageBox.Show(this, "Сохранено сеток: " + total + "\nНазваний с добавленным номером: " + renamed + "\n\n" + dialog.FileName +
                    (backup == null ? "" : "\n\nКопия прежнего результата:\n" + backup) +
                    "\n\nДля установки закройте Dota 2. Сохраните копию прежнего файла игры, затем замените его результатом.", "Готово", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        catch (Exception e) { MessageBox.Show(this, e.Message, "Не удалось объединить", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length==2&&args[0]=="--apply-update"){AppUpdater.Apply(args[1]);return;}
        bool resumed=args.Length==2&&args[0]=="--after-update";
        bool skip=args.Length==1&&args[0]=="--skip-update";
        var window=new MainWindow(resumed||skip?new string[0]:args);
        if(resumed)
        {
            try{var sources=AppUpdater.Resume(args[1],window);window.Shown+=delegate{window.RestoreSourceFiles(sources);};}
            catch(Exception e){window.Dispose();MessageBox.Show(e.Message,"whoqigami • обновление");return;}
        }
        else if(!skip)window.Shown+=delegate{window.CheckForUpdates(false);};
        Application.Run(window);
    }
}











