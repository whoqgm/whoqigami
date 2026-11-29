using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

public sealed class UpdateManifest
{
    public string version;
    public string url;
    public string sha256;
    public long size;
    public string signature;
}
public sealed class UpdateJob
{
    public int parentPid;
    public long parentStarted;
    public int helperPid;
    public string target;
    public string[] files;
    public UpdateManifest manifest;
}

public static class AppUpdater
{
    public const string Repository="whoqgm/whoqigami";
    public const string ManifestUrl="https://github.com/"+Repository+"/releases/latest/download/update.json";
    public const long MaximumBytes=100*1024*1024;
    static bool busy;
    public static string PublicKey()
    {
        using(var stream=typeof(AppUpdater).Assembly.GetManifestResourceStream("update-public.xml"))
        using(var reader=new StreamReader(stream))return reader.ReadToEnd();
    }
    public static byte[] SigningPayload(UpdateManifest m)
    {
        return Encoding.UTF8.GetBytes("whoqigami-update-v1\n"+m.version+"\n"+m.url+"\n"+m.sha256+"\n"+m.size.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
    public static void ValidateManifest(UpdateManifest m,string publicKey)
    {
        Version parsed;Uri uri;
        if(m==null||!Version.TryParse(m.version,out parsed)||parsed.Build<0||parsed.Revision<0)throw new Exception("Некорректная версия обновления.");
        if(!Uri.TryCreate(m.url,UriKind.Absolute,out uri)||uri.Scheme!="https"||uri.Host!="github.com"||uri.UserInfo!=""||!uri.IsDefaultPort||uri.Query!=""||uri.Fragment!=""||!uri.AbsolutePath.StartsWith("/"+Repository+"/releases/download/",StringComparison.Ordinal)||!uri.AbsolutePath.EndsWith("/whoqigami.exe",StringComparison.Ordinal))throw new Exception("Недопустимый адрес обновления.");
        if(m.size<1024||m.size>MaximumBytes||m.sha256==null||!System.Text.RegularExpressions.Regex.IsMatch(m.sha256,"\\A[0-9a-f]{64}\\z"))throw new Exception("Некорректный размер или контрольная сумма.");
        using(var rsa=new RSACryptoServiceProvider())
        {
            rsa.PersistKeyInCsp=false;rsa.FromXmlString(publicKey);
            if(!rsa.VerifyData(SigningPayload(m),CryptoConfig.MapNameToOID("SHA256"),Convert.FromBase64String(m.signature)))throw new Exception("Подпись обновления не подтверждена.");
        }
    }
    public static string Hash(string path)
    {
        using(var sha=SHA256.Create())using(var input=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
    }
    public static void ValidatePackage(string path,UpdateManifest m)
    {
        if(new FileInfo(path).Length!=m.size||Hash(path)!=m.sha256)throw new Exception("Загруженный файл повреждён. Старая версия сохранена.");
        if(AssemblyName.GetAssemblyName(path).Version!=new Version(m.version))throw new Exception("Версия файла не соответствует выпуску.");
    }
    static void Download(string url,Stream destination,long maximum)
    {
        ServicePointManager.SecurityProtocol|=(SecurityProtocolType)3072;
        var request=(HttpWebRequest)WebRequest.Create(url);
        request.UserAgent="whoqigami-updater/1.0";request.Timeout=15000;request.ReadWriteTimeout=15000;
        request.AllowAutoRedirect=true;request.MaximumAutomaticRedirections=5;
        using(var response=(HttpWebResponse)request.GetResponse())
        {
            if(response.ResponseUri.Scheme!="https")throw new Exception("Обновления доступны только по HTTPS.");
            if(response.ContentLength>maximum)throw new Exception("Обновление превышает допустимый размер.");
            using(var input=response.GetResponseStream())
            {
                var buffer=new byte[65536];long total=0;int length;var watch=Stopwatch.StartNew();
                while((length=input.Read(buffer,0,buffer.Length))>0)
                {
                    total+=length;if(total>maximum||watch.Elapsed>TimeSpan.FromMinutes(3))throw new Exception("Загрузка обновления прервана: превышен лимит.");
                    destination.Write(buffer,0,length);
                }
            }
        }
    }
    public static UpdateManifest FetchManifest()
    {
        using(var memory=new MemoryStream())
        {
            Download(ManifestUrl,memory,65536);
            var m=GridCore.Json().Deserialize<UpdateManifest>(Encoding.UTF8.GetString(memory.ToArray()));
            ValidateManifest(m,PublicKey());return m;
        }
    }
    public static void Check(Form owner,bool manual,Func<string[]> currentFiles)
    {
        if(busy){if(manual)MessageBox.Show(owner,"Проверка или загрузка обновления уже выполняется.","whoqigami");return;}
        busy=true;
        Task.Factory.StartNew(delegate
        {
            UpdateManifest manifest=null;Exception failure=null;
            try{manifest=FetchManifest();}catch(Exception e){failure=e;}
            if(owner.IsDisposed||!owner.IsHandleCreated){busy=false;return;}
            try{owner.BeginInvoke((Action)delegate
            {
                busy=false;
                if(failure!=null)
                {
                    if(manual)MessageBox.Show(owner,"Не удалось проверить обновления. Программой можно продолжать пользоваться.\n\n"+failure.Message,"whoqigami • обновления",MessageBoxButtons.OK,MessageBoxIcon.Information);
                    return;
                }
                if(new Version(manifest.version)<=typeof(AppUpdater).Assembly.GetName().Version)
                {
                    if(manual)MessageBox.Show(owner,"Установлена актуальная версия.","whoqigami • обновления");return;
                }
                if(MessageBox.Show(owner,"Доступна версия "+manifest.version+".\n\nСкачать обновление? После загрузки программа перезапустится. Список добавленных файлов восстановится.","whoqigami • обновление",MessageBoxButtons.YesNo,MessageBoxIcon.Information)!=DialogResult.Yes)return;
                StartDownload(owner,manifest,currentFiles);
            });}catch(InvalidOperationException){busy=false;}
        });
    }
    static void StartDownload(Form owner,UpdateManifest manifest,Func<string[]> currentFiles)
    {
        busy=true;string folder=NewFolder();
        var progress=new Form{Text="whoqigami • обновление",ClientSize=new Size(440,110),FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,ControlBox=false,ShowInTaskbar=false,BackColor=Color.FromArgb(17,24,34),ForeColor=Color.White};
        progress.Controls.Add(new Label{Text="Скачивание и проверка обновления…",AutoSize=false,Bounds=new Rectangle(20,20,400,35),Font=new Font("Segoe UI",11)});
        progress.Controls.Add(new ProgressBar{Style=ProgressBarStyle.Marquee,Bounds=new Rectangle(20,65,400,20)});
        // Modal progress prevents file-list edits or application closure during the handoff.
        progress.Shown+=delegate
        {
            Task.Factory.StartNew(delegate
            {
                Exception failure=null;
                try
                {
                    using(var output=new FileStream(Path.Combine(folder,"package.exe"),FileMode.CreateNew))Download(manifest.url,output,manifest.size);
                    ValidatePackage(Path.Combine(folder,"package.exe"),manifest);
                    File.Copy(Application.ExecutablePath,Path.Combine(folder,"updater.exe"));
                    // Check write access before closing the running version.
                    string probe=Path.Combine(Path.GetDirectoryName(Application.ExecutablePath),".whoqigami-"+Guid.NewGuid().ToString("N")+".tmp");
                    using(File.Create(probe)){}File.Delete(probe);
                }
                catch(Exception e){failure=e;}
                progress.BeginInvoke((Action)delegate
                {
                    progress.Close();progress.Dispose();busy=false;
                    if(failure!=null){CleanFolder(folder);MessageBox.Show(owner,"Обновление не установлено. Текущая версия не изменена.\n\n"+failure.Message,"whoqigami",MessageBoxButtons.OK,MessageBoxIcon.Warning);return;}
                    try
                    {
                        var process=Process.GetCurrentProcess();
                        var job=new UpdateJob{parentPid=process.Id,parentStarted=process.StartTime.ToUniversalTime().Ticks,target=Application.ExecutablePath,files=currentFiles(),manifest=manifest};
                        string path=Path.Combine(folder,"job.json");File.WriteAllText(path,GridCore.Json().Serialize(job),new UTF8Encoding(false));
                        Process.Start(new ProcessStartInfo(Path.Combine(folder,"updater.exe"),"--apply-update "+Quote(path)){UseShellExecute=false,CreateNoWindow=true});
                        owner.Close();
                    }
                    catch(Exception e){CleanFolder(folder);MessageBox.Show(owner,"Не удалось запустить обновление.\n"+e.Message,"whoqigami");}
                });
            });
        };
        progress.ShowDialog(owner);
    }
    static string NewFolder(){string folder=Path.Combine(Path.GetTempPath(),"whoqigami-update-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);return folder;}
    static bool IsUpdateFolder(string folder)
    {
        string full=Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        return string.Equals(Path.GetDirectoryName(full),Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar),StringComparison.OrdinalIgnoreCase)&&System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(full),"\\Awhoqigami-update-[0-9a-f]{32}\\z")&&(File.GetAttributes(full)&FileAttributes.ReparsePoint)==0;
    }
    static void CleanFolder(string folder)
    {
        try
        {
            if(!Directory.Exists(folder)||!IsUpdateFolder(folder))return;
            // Only our fixed files; never recursively delete arbitrary directory contents.
            foreach(string name in new[]{"package.exe","updater.exe","job.json","ready"})
            {string file=Path.Combine(folder,name);if(File.Exists(file))File.Delete(file);}
            Directory.Delete(folder,false);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static UpdateJob LoadJob(string path)
    {
        if(Path.GetFileName(path)!="job.json"||!IsUpdateFolder(Path.GetDirectoryName(path)))throw new Exception("Недопустимое задание обновления.");
        var job=GridCore.Json().Deserialize<UpdateJob>(File.ReadAllText(path));ValidateManifest(job.manifest,PublicKey());
        if(!Path.IsPathRooted(job.target)||Path.GetExtension(job.target).ToLowerInvariant()!=".exe")throw new Exception("Недопустимый путь приложения.");
        return job;
    }
    public static string Quote(string value)
    {
        // Windows command-line quoting (including quotes and trailing backslashes).
        var result=new StringBuilder("\"");int slashes=0;
        foreach(char c in value){if(c=='\\'){slashes++;continue;}if(c=='"'){result.Append('\\',slashes*2+1);result.Append(c);}else{result.Append('\\',slashes);result.Append(c);}slashes=0;}
        result.Append('\\',slashes*2);return result.Append('"').ToString();
    }
    public static int Apply(string path)
    {
        string staged=null,backup=null;UpdateJob job=null;bool replaced=false;
        try
        {
            job=LoadJob(path);string folder=Path.GetDirectoryName(path);
            if(!string.Equals(Application.ExecutablePath,Path.Combine(folder,"updater.exe"),StringComparison.OrdinalIgnoreCase))throw new Exception("Обновление запущено из неверного каталога.");
            Process parent=null;
            try{parent=Process.GetProcessById(job.parentPid);}catch(ArgumentException){}
            if(parent!=null)
            {
                using(parent)
                {
                    if(!parent.HasExited)
                    {
                        if(parent.StartTime.ToUniversalTime().Ticks!=job.parentStarted)throw new Exception("Исходная программа не найдена.");
                        if(!parent.WaitForExit(30000))throw new Exception("Закройте программу и повторите обновление.");
                    }
                }
            }
            ValidatePackage(Path.Combine(folder,"package.exe"),job.manifest);
            if(AssemblyName.GetAssemblyName(job.target).Version>=new Version(job.manifest.version))throw new Exception("Эта версия уже установлена.");
            string id=Path.GetFileName(folder).Substring("whoqigami-update-".Length);
            staged=Path.Combine(Path.GetDirectoryName(job.target),".whoqigami-"+id+".tmp");backup=staged+".bak";
            File.Copy(Path.Combine(folder,"package.exe"),staged,false);ValidatePackage(staged,job.manifest);
            File.Replace(staged,job.target,backup);replaced=true;
            job.helperPid=Process.GetCurrentProcess().Id;File.WriteAllText(path,GridCore.Json().Serialize(job),new UTF8Encoding(false));
            var child=Process.Start(new ProcessStartInfo(job.target,"--after-update "+Quote(path)){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(job.target)});
            bool ready=false;
            for(int i=0;i<150;i++){if(File.Exists(Path.Combine(folder,"ready"))){ready=true;break;}if(child.HasExited)break;Thread.Sleep(200);}
            if(!ready){if(!child.HasExited){child.Kill();child.WaitForExit(5000);}throw new Exception("Новая версия не запустилась. Восстановлена предыдущая версия.");}
            File.Delete(backup);return 0;
        }
        catch(Exception e)
        {
            string rollbackError="";
            if(replaced&&backup!=null&&File.Exists(backup))
            {
                try{File.Replace(backup,job.target,null);Process.Start(new ProcessStartInfo(job.target,"--skip-update"){UseShellExecute=false});}
                catch(Exception rollback){rollbackError="\nНе удалось восстановить автоматически. Резервная копия: "+backup+"\n"+rollback.Message;}
            }
            MessageBox.Show("Обновление не завершено.\n\n"+e.Message+rollbackError,"whoqigami • обновление",MessageBoxButtons.OK,MessageBoxIcon.Warning);return 1;
        }
        finally{if(staged!=null&&File.Exists(staged))try{File.Delete(staged);}catch(IOException){}}
    }
    public static string[] Resume(string path,Form window)
    {
        var job=LoadJob(path);
        if(!string.Equals(Path.GetFullPath(job.target),Application.ExecutablePath,StringComparison.OrdinalIgnoreCase)||typeof(AppUpdater).Assembly.GetName().Version!=new Version(job.manifest.version))throw new Exception("Неверная версия после обновления.");
        window.Shown+=delegate
        {
            string folder=Path.GetDirectoryName(path);File.WriteAllText(Path.Combine(folder,"ready"),"ready");
            Task.Factory.StartNew(delegate{try{Process.GetProcessById(job.helperPid).WaitForExit(40000);}catch(ArgumentException){}CleanFolder(folder);});
        };
        return job.files??new string[0];
    }
}
