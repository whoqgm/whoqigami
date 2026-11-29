using System;
using System.IO;
using System.Security.Cryptography;

static class UpdateTests
{
    static int checks;
    static void Check(bool condition,string name){if(!condition)throw new Exception(name);Console.WriteLine("PASS "+name);checks++;}
    static void Reject(Action action,string name){try{action();}catch{Check(true,name);return;}throw new Exception("Accepted invalid input: "+name);}
    static void Main()
    {
        using(var rsa=new RSACryptoServiceProvider(2048))
        {
            rsa.PersistKeyInCsp=false;
            string package="outputs/whoqigami_grid_merger.exe";
            var m=new UpdateManifest{version=System.Reflection.AssemblyName.GetAssemblyName(package).Version.ToString(),url="https://github.com/whoqgm/whoqigami/releases/download/v1.11.1/whoqigami.exe",sha256=AppUpdater.Hash(package),size=new FileInfo(package).Length};
            m.signature=Convert.ToBase64String(rsa.SignData(AppUpdater.SigningPayload(m),CryptoConfig.MapNameToOID("SHA256")));
            AppUpdater.ValidateManifest(m,rsa.ToXmlString(false));Check(true,"signed manifest accepted");
            AppUpdater.ValidatePackage(package,m);Check(true,"real package hash and version verified");
            string actualVersion=m.version;m.version="99.0.0.0";Reject(delegate{AppUpdater.ValidateManifest(m,rsa.ToXmlString(false));},"tampered version rejected");m.version=System.Reflection.AssemblyName.GetAssemblyName(package).Version.ToString();
            string url=m.url;m.url="http://github.com/whoqgm/whoqigami/releases/download/v1.11.1/whoqigami.exe";Reject(delegate{AppUpdater.ValidateManifest(m,rsa.ToXmlString(false));},"HTTP rejected");
            m.url="https://example.com/whoqigami.exe";Reject(delegate{AppUpdater.ValidateManifest(m,rsa.ToXmlString(false));},"foreign download host rejected");m.url=url;
            string hash=m.sha256;m.sha256=new string('0',64);Reject(delegate{AppUpdater.ValidatePackage(package,m);},"wrong package hash rejected");m.sha256=hash;
            long size=m.size;m.size=AppUpdater.MaximumBytes+1;Reject(delegate{AppUpdater.ValidateManifest(m,rsa.ToXmlString(false));},"oversized package rejected");m.size=size;
            using(var wrong=new RSACryptoServiceProvider(2048)){wrong.PersistKeyInCsp=false;Reject(delegate{AppUpdater.ValidateManifest(m,wrong.ToXmlString(false));},"different signing key rejected");}
            Check(new Version("1.11.10.0")>new Version("1.11.2.0"),"numeric version comparison");
            Check(AppUpdater.Quote("C:\\My Folder\\file.exe")=="\"C:\\My Folder\\file.exe\"","paths containing spaces quoted");
            File.WriteAllText("work/update-test-manifest.json",GridCore.Json().Serialize(m));
            Console.WriteLine("ALL "+checks+" UPDATE CHECKS PASSED");
        }
    }
}

