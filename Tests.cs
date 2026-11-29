using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

public static class Tests
{
    static int checks;
    static void Check(bool ok, string text) { if (!ok) throw new Exception(text); checks++; Console.WriteLine("PASS " + text); }
    static void Reject(Action action, string text) { bool rejected = false; try { action(); } catch { rejected = true; } Check(rejected, text); }
    static string Fixture(string name)
    {
        return "{\"version\":3,\"configs\":[{\"config_name\":" + GridCore.Json().Serialize(name) + ",\"categories\":[{\"category_name\":\".\",\"x_position\":12.125,\"y_position\":-3.5,\"width\":0,\"height\":0,\"hero_ids\":[],\"custom\":\"preserved\"}]}]}";
    }
    [STAThread]
    public static int Main()
    {
        string dir = Path.Combine(Path.GetTempPath(), "whoqigami-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var files = new List<GridFile>();
            for (int i = 0; i < 5; i++)
            {
                string p = Path.Combine(dir, "сетка " + i + ".json");
                File.WriteAllText(p, Fixture(i == 4 ? "Кот (2)" : "Кот"), new UTF8Encoding(i == 1));
                files.Add(GridCore.Load(p));
            }
            int count, renamed;
            string result = GridCore.Merge(files, out count, out renamed);
            Check(result.StartsWith("{\r\n    \"version\": 3,")&&result.Contains("\"configs\":\r\n    ["),"output uses indented multiline JSON with array brackets on new lines");
            string tricky="{\"name\":\"Кот \\\"[],:{}\\\" \\\\ путь\\nстрока\",\"number\":232.394867,\"empty\":[],\"object\":{}}";
            Check(GridCore.Json().Serialize(GridCore.Json().DeserializeObject(tricky))==GridCore.Json().Serialize(GridCore.Json().DeserializeObject(GridCore.FormatJson(tricky))),"formatting preserves quotes, backslashes, Unicode, numbers and empty containers");
            Check(count == 5 && renamed == 3, "5 files become 5 grids; duplicate names renamed");
            string output = Path.Combine(dir, "hero_grid_config.json");
            Check(GridCore.Save(output, result, files.Select(f => f.Path)) == null, "save new output");
            var loaded = GridCore.Load(output);
            var names = loaded.Configs.Select(c => (string)((Dictionary<string, object>)c)["config_name"]).ToList();
            Check(names.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 5 && names.Contains("Кот (2)"), "unique names including reserved numbered names");
            var originalCat = (Dictionary<string, object>)((object[])((Dictionary<string, object>)files[0].Configs[0])["categories"])[0];
            var savedCat = (Dictionary<string, object>)((object[])((Dictionary<string, object>)loaded.Configs[0])["categories"])[0];
            Check(GridCore.Json().Serialize(originalCat) == GridCore.Json().Serialize(savedCat), "decorative dots, coordinates and unknown fields preserved");
            Check((string)((Dictionary<string, object>)files[1].Configs[0])["config_name"] == "Кот", "merge does not mutate sources");
            string before = File.ReadAllText(files[0].Path);
            Reject(() => GridCore.Save(files[0].Path, result, files.Select(f => f.Path)), "refuse source overwrite");
            Check(File.ReadAllText(files[0].Path) == before, "source bytes unchanged");
            File.WriteAllText(output, "previous result");
            string backup = GridCore.Save(output, result, files.Select(f => f.Path));
            Check(File.ReadAllText(backup) == "previous result" && GridCore.Load(output).Configs.Length == 5, "atomic overwrite with intact backup");
            string again = GridCore.Merge(new[] {loaded, files[0]}, out count, out renamed);
            Check(count == 6, "multi-grid inputs retain every grid");
            string bad = Path.Combine(dir, "bad.json");
            File.WriteAllText(bad, "{garbage"); Reject(() => GridCore.Load(bad), "invalid JSON rejected");
            File.WriteAllText(bad, Fixture("x").Replace("\"version\":3", "\"version\":4")); Reject(() => GridCore.Load(bad), "unsupported version rejected");
            File.WriteAllText(bad, "{\"version\":3,\"configs\":[{}]}"); Reject(() => GridCore.Load(bad), "invalid grid rejected");
            File.WriteAllText(bad, Fixture("x").Replace("\"hero_ids\":[]", "\"hero_ids\":[\"bad\"]")); Reject(() => GridCore.Load(bad), "invalid hero IDs rejected");
            File.WriteAllText(bad, "{\"version\":3,\"configs\":[]}");
            var empty = GridCore.Load(bad); Reject(() => GridCore.Merge(new[] {empty}, out count, out renamed), "empty-only merge rejected");
            files[1].Root["extra"] = 1; files[2].Root["extra"] = 2;
            Reject(() => GridCore.Merge(files, out count, out renamed), "conflicting metadata rejected");
            Application.EnableVisualStyles();
            using (var window = new MainWindow(new string[0]))
            {
                window.Show(); Application.DoEvents();
                Check(window.Visible && window.Handle != IntPtr.Zero, "GUI opens");
                Check(typeof(MainWindow).Assembly.GetManifestResourceNames().Contains("background.png"), "background embedded in executable");
                var save = window.Controls.OfType<GlassButton>().Single(b => b.Text == "Объединить и сохранить");
                Check(!save.Enabled, "save disabled when no grids");
                Check(save is GlassButton, "rounded custom button is active");
                using(var preview = new System.Drawing.Bitmap(window.Width,window.Height)) {
                    window.DrawToBitmap(preview,new System.Drawing.Rectangle(0,0,window.Width,window.Height));
                    preview.Save("work/preview-empty.png");
                }
                typeof(MainWindow).GetMethod("AddFiles", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(window, new object[] { files.Select(f => f.Path).ToArray() });
                Application.DoEvents();
                var surface=window.Controls.OfType<GlassSurface>().Single();
                var table=surface.Controls.OfType<ListView>().Single();
                Check(save.Enabled && table.Items.Count == 5, "GUI loads five files and enables merge");
                Check(table.Parent==surface, "file list is contained inside its background panel");
                Check(table.Items[0].Bounds.Height>0 && table.Visible, "loaded file rows have visible bounds");
                using(var preview = new System.Drawing.Bitmap(window.Width,window.Height)) {
                    window.DrawToBitmap(preview,new System.Drawing.Rectangle(0,0,window.Width,window.Height));
                    preview.Save("work/preview-loaded.png");
                }
                float originalFont=save.Font.Size;
                foreach(var size in new[]{new System.Drawing.Size(864,541),new System.Drawing.Size(920,660),new System.Drawing.Size(1200,800),new System.Drawing.Size(1020,740)})
                {
                    window.ClientSize=size;window.Refresh();Application.DoEvents();
                    Check(window.Controls.Cast<Control>().All(c=>window.ClientRectangle.Contains(c.Bounds)),"controls stay inside window at "+size);
                    Check(surface.ClientRectangle.Contains(table.Bounds)&&table.Visible&&table.Items.Count==5,"loaded list stays inside panel at "+size);
                    Check(!save.Bounds.IntersectsWith(surface.Bounds),"save button does not overlap list at "+size);
                    if(size.Width==864)Check(save.Font.Size>=11&&save.Height<44,"compact window scales text and buttons");
                    using(var preview=new System.Drawing.Bitmap(window.Width,window.Height))
                    {
                        window.DrawToBitmap(preview,new System.Drawing.Rectangle(0,0,window.Width,window.Height));
                        preview.Save("work/preview-"+size.Width+".png");
                    }
                }
                Check(window.Controls.OfType<GlassButton>().Any(b=>b.Text=="i"&&b.AccessibleName=="Как пользоваться"),"help button has accessible description");
                var binding=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                var cacheField=typeof(MainWindow).GetField("backdropCache",binding);
                var initialCache=cacheField.GetValue(window);
                typeof(MainWindow).GetMethod("OnResizeBegin",binding).Invoke(window,new object[]{EventArgs.Empty});
                var watch=System.Diagnostics.Stopwatch.StartNew();
                for(int step=0;step<40;step++)
                {
                    window.ClientSize=new System.Drawing.Size(920+step*3,660+step*2);
                    window.Refresh();Application.DoEvents();
                }
                watch.Stop();
                Check(object.ReferenceEquals(initialCache,cacheField.GetValue(window)),"live resizing reuses background bitmap");
                typeof(MainWindow).GetMethod("OnResizeEnd",binding).Invoke(window,new object[]{EventArgs.Empty});
                window.Refresh();Application.DoEvents();
                Check(((System.Drawing.Bitmap)cacheField.GetValue(window)).Size==window.ClientSize,"resize end rebuilds background at final size");
                Check(window.Controls.Cast<Control>().All(c=>window.ClientRectangle.Contains(c.Bounds)),"resize end applies final layout");
                Console.WriteLine("40 live resize steps: "+watch.ElapsedMilliseconds+" ms");
                var clear=window.Controls.OfType<GlassButton>().Single(b=>b.Text=="Очистить");
                clear.PerformClick();Application.DoEvents();
                Check(table.Items.Count==0&&!save.Enabled,"clear resets file list and merge state");
                var dropData=new DataObject(DataFormats.FileDrop,files.Select(f=>f.Path).ToArray());
                var dragArgs=new DragEventArgs(dropData,0,0,0,DragDropEffects.Copy,DragDropEffects.None);
                typeof(Control).GetMethod("OnDragEnter",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(table,new object[]{dragArgs});
                Check(dragArgs.Effect==DragDropEffects.Copy,"file list accepts dragged files");
                typeof(Control).GetMethod("OnDragDrop",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(table,new object[]{dragArgs});
                Application.DoEvents();
                Check(table.Items.Count==5&&save.Enabled,"dropping five files into the list displays all five");
                Check(table.Parent==surface&&table.Visible,"dropped files stay visible inside the panel");
                table.Items[0].Selected=true;
                window.Controls.OfType<GlassButton>().Single(b=>b.Text=="Убрать выбранные").PerformClick();
                Check(table.Items.Count==4,"custom remove button removes the selected file");
                window.Close();
            }
            Console.WriteLine("ALL " + checks + " CHECKS PASSED"); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { Directory.Delete(dir, true); }
    }
}



