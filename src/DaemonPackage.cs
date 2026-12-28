
using System;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace CodexTray
{
    // Pinned complete official CLI package; downloaded only when the bundled CLI
    // cannot start a daemon and no trusted complete local package can be found.
    internal static class DaemonPackage
    {
        internal const string Version="0.180.0";
        internal const long ArchiveBytes=209374184L;
        internal const string ArchiveSHA="D2A45511115CA306FE7827D55E202AF3AC25A200962A6AC4CDBB35A621DCFA8B";
        internal const string ExeSHA="1CED3037C27AB68BD7E53E7EF5801293FEA743EC7474B6318D2788C8D0BBF9A2";
        internal const string Url="https://github.com/openai/codex/releases/download/rust-v0.180.0/codex-package-x86_64-pc-windows-msvc.tar.gz";
        private static readonly object Gate=new object();
        private static readonly Dictionary<string,long> LastDownload=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);

        internal static bool IsCompleteLayout(string exe)
        {
            try
            {
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe) ||
                    !Path.GetFileName(exe).Equals("codex.exe",StringComparison.OrdinalIgnoreCase)) return false;
                string dir=Path.GetDirectoryName(Path.GetFullPath(exe));
                if (!Path.GetFileName(dir).Equals("bin",StringComparison.OrdinalIgnoreCase)) return false;
                string root=Directory.GetParent(dir).FullName;
                string manifest=Path.Combine(root,"codex-package.json");
                if (!File.Exists(manifest) || new FileInfo(manifest).Length>32768) return false;
                var m=new JavaScriptSerializer {MaxJsonLength=32768}.DeserializeObject(File.ReadAllText(manifest)) as Dictionary<string,object>;
                object variant,target,entry;
                return m!=null && m.TryGetValue("variant",out variant) && Equals(variant,"codex") &&
                    m.TryGetValue("target",out target) && Equals(target,"x86_64-pc-windows-msvc") &&
                    m.TryGetValue("entrypoint",out entry) && Equals(entry,"bin/codex.exe") &&
                    File.Exists(Path.Combine(root,"bin","codex-exec-server.exe")) &&
                    File.Exists(Path.Combine(root,"bin","codex-code-mode-host.exe")) &&
                    File.Exists(Path.Combine(root,"codex-path","rg.exe")) &&
                    File.Exists(Path.Combine(root,"codex-resources","codex-command-runner.exe"));
            }
            catch { return false; }
        }

        internal static string HashFile(string path)
        {
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","");
        }

        private static readonly Dictionary<string,string> PinnedFiles=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
            {"bin/codex-code-mode-host.exe","117CFE4509A3F0510C40962D47E8032203CAF97E3406A9D516306E92118E8936"},
            {"bin/codex-exec-server.exe","967A30B8C39B06985E5B2526DC14F6B2F4C53570BFB7F2CDA7E100798FF74734"},
            {"bin/codex.exe","1CED3037C27AB68BD7E53E7EF5801293FEA743EC7474B6318D2788C8D0BBF9A2"},
            {"codex-package.json","FF5AFC052235091AFE18E9FDAC0C7B276D6CCB4A130C4EFF73563749432CCBC2"},
            {"codex-path/rg.exe","A140AC0EC5346E6AA59E13BDB09F001237632BAFCEDE54C13B885E08EFCECF64"},
            {"codex-resources/codex-command-runner.exe","5433B855171D9EE40A76636640FB85A8F036617B63326ABFEE1A0AD0278A8039"},
            {"codex-resources/codex-windows-sandbox-setup.exe","21A047337C2225F5918A37814502984E69DF983A3882F740DA3787B9A381CA5D"},
            {"codex-resources/voice/bin/codex-voice-host.exe","4037EEF8C79FEAC96679134DA3F5696205547FA1025FB9D6A23D0997FCCBBBD4"},
            {"codex-resources/voice/bin/gio-2.0-0.dll","8CFA7674B337B7B403A0CACB0D82AB29E0C3EA853BB84B0FFF87A0F1F828D5C9"},
            {"codex-resources/voice/bin/glib-2.0-0.dll","A35D83BE57F4C81355C69DACD0550012E8E66AFCA93CE3357DE1967BAA0E0750"},
            {"codex-resources/voice/bin/gmodule-2.0-0.dll","AB7F8506073A5DAC5E443BE4D651807A75764EB750C1194519BEA960340094D8"},
            {"codex-resources/voice/bin/gobject-2.0-0.dll","AF929803F1916B432D614129664B08655912DE028341A116C6C6F634AC3AF026"},
            {"codex-resources/voice/bin/gstapp-1.0-0.dll","71DAF6134C1E93B7B5A192684EAC8F86195AC6E2B0B040AD0A975548D588728A"},
            {"codex-resources/voice/bin/gstapp.dll","19B50181CD4E853F6F5C70E805346F61BFE572B67C2699444A6785BAD558BBB7"},
            {"codex-resources/voice/bin/gstaudio-1.0-0.dll","60D22BEE28EFFE32E23F84869BE2A9184D43BC9D74B28D3A605A3F9F34E40027"},
            {"codex-resources/voice/bin/gstaudioconvert.dll","63059241FB13F0FCC6B132CAA1C5ABC81CD5A8981D36AD1EAEB970B22B434E04"},
            {"codex-resources/voice/bin/gstaudioresample.dll","5D46B6DD5AFDE5A8CC0088A5957A552D71CBB7E9377275559696116897DBF94E"},
            {"codex-resources/voice/bin/gstbase-1.0-0.dll","625CFB2599B5E3A0D9AD52BC6938B64EA434D6040C8D10AC6F2CB0BD03EA650F"},
            {"codex-resources/voice/bin/gstcoreelements.dll","C576A657092E21EFDA2B65D02DD6B380A1BAA8E642D599D81ACC8A6092730809"},
            {"codex-resources/voice/bin/gstnet-1.0-0.dll","756BF66441B274499A9B50213A5DBFD14E5719DEB8F310368526AF5777C31852"},
            {"codex-resources/voice/bin/gstopus.dll","F5043C6DEC72B37F70D6A72FEC753B4B4DC4E7B40432EAD98ED095F6160C6AD5"},
            {"codex-resources/voice/bin/gstpbutils-1.0-0.dll","BCC00B4775CDD2477AD78D3979E47B732AE8625AB37EDF955BBA16CAC1A339D2"},
            {"codex-resources/voice/bin/gstreamer-1.0-0.dll","5E25725FA9D458C666497C7D66C3989E2E504BC10772EBA454B00370C581E391"},
            {"codex-resources/voice/bin/gstrtp-1.0-0.dll","EF04388054623ABEE742D57CC388046E7984BCA71029A5DB357575FCB3BA3396"},
            {"codex-resources/voice/bin/gstrtp.dll","A7B6F27B25FB5BD1E3F5DFACD5B0545FF7CDC8412058750B5D022D4E9443FFD4"},
            {"codex-resources/voice/bin/gstrtpmanager.dll","4C532BBF3994D98E6DF85642EDABC6D938C8344D7A238A71F6D34A20919357B4"},
            {"codex-resources/voice/bin/gsttag-1.0-0.dll","47C24EF174C4EC98272C71C3E5FACB875370526DB14A7D811816E9D5DC3EEB42"},
            {"codex-resources/voice/bin/gstvideo-1.0-0.dll","C9137D1F6A8B1A1C6E4746BDFB409026C47FA86A498B56540C094BF0ABB4854B"},
            {"codex-resources/voice/bin/intl-8.dll","4BC0426DA0C7F1E7D299777C5EF6BE336785792722FFBD21CBEB88DBC2C26E7E"},
            {"codex-resources/voice/bin/libffi-8.dll","AE530C04AC685B3DD5D16BCD4EDB37277EF77050FCD20DEA9DCEA51AE78FF15A"},
            {"codex-resources/voice/bin/opus.dll","F8923756E84E44815F41CE403EA0BBC1646935B7FA90953AF72FA98962A8028E"},
            {"codex-resources/voice/bin/pcre2-8.dll","BEB4AFEA42BC399B4442495AC5F1F03042404AD0123DDA0045D2536292B0ACA0"},
            {"codex-resources/voice/bin/vcruntime140.dll","184146852727A9DB4EEA06178716BEC3CDBB1015C911F6B0F915B184AD7775B2"},
            {"codex-resources/voice/bin/z.dll","F328BD02B5F7262893D293454CAD4C7EDD1A20D4E6C0A3EF8C73D7B8D7175607"},
            {"codex-resources/voice/licenses/LGPL-2.1.txt","C7CE1276717604C29C5469179A2F368EAC42846557BE671BB52F4E16E884B2AD"},
            {"codex-resources/voice/licenses/libffi.txt","E2A9B884B1C5D718EFD6121457A1FBE7ECE431352CA75C901260CEF2E7D040E5"},
            {"codex-resources/voice/licenses/Opus.txt","CBD8BD07329A234413710C02B19D22C0CF78FC451882593E817130779B5455E3"},
            {"codex-resources/voice/licenses/PCRE2.md","4195C519DCFE4A4FFEDC4B8CCC5D49E4DD02EFD5ECE6B69A4FBA5D20080902A9"},
            {"codex-resources/voice/licenses/proxy-libintl.txt","AA092600E3F475F0A55821FB9C529583D8E23E41BF0461254F02FCF94D3A32C2"},
            {"codex-resources/voice/licenses/sljit.txt","37C7A090FC61388430D63FC97BF8A22FFCE92D3CA2249AAC572CFAF411D3070F"},
            {"codex-resources/voice/licenses/zlib.txt","439C75AB12B340C5362B9D4B08FF05EC3A4D0EB7667A6FFF49A9B16D8795C78E"},
            {"codex-resources/voice/manifest.json","F54620F03443124AC003BA1D34E82B9DB545D5F786CC41EC6F20BB303B11387E"},
            {"codex-resources/voice/NOTICE.md","473FCF8CCB68CE726111D016D133F0555ADBA730D057591512F3F71FB46AEB6E"},
            {"codex-resources/voice/runtime.json","07F7C68B5FD43C903408B5B7C559E811F46059DD9693BC0ACC06A129792C9392"},
            {"codex-resources/voice/sources.json","5613F37012EFFC3E28CDAD52A7C88B9098AAAF7AAE43F3CB7199F55FFBB15908"},
            {"codex-resources/voice/windows-crt.json","D16939BC85DA395DED5411724FED84FFD36810B78D47C756CF094B0956BC3892"},
        };
        internal static bool VerifyPinnedLayout(string exe)
        {
            if (!IsCompleteLayout(exe)) return false;
            try
            {
                string root=Directory.GetParent(Path.GetDirectoryName(Path.GetFullPath(exe))).FullName;
                if ((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0) return false;
                var dirs=new Stack<string>();dirs.Push(root);var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                while(dirs.Count>0)
                {
                    string dir=dirs.Pop();
                    foreach(string path in Directory.GetFileSystemEntries(dir))
                    {
                        var attr=File.GetAttributes(path);
                        if((attr&FileAttributes.ReparsePoint)!=0)return false;
                        if((attr&FileAttributes.Directory)!=0){dirs.Push(path);continue;}
                        string relative=path.Substring(root.Length+1).Replace('\\','/');
                        string expected;
                        if(!PinnedFiles.TryGetValue(relative,out expected)||!string.Equals(HashFile(path),expected,StringComparison.OrdinalIgnoreCase))return false;
                        if(!seen.Add(relative))return false;
                    }
                }
                return seen.SetEquals(PinnedFiles.Keys);
            }
            catch{return false;}
        }

        internal static string FindExisting(string home)
        {
            var candidates=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string> add=delegate(string p){try{if(!string.IsNullOrWhiteSpace(p)&&File.Exists(p))candidates.Add(Path.GetFullPath(p));}catch{}};
            add(Path.Combine(home,"packages","app-server-daemon","current","bin","codex.exe"));
            add(Path.Combine(home,"packages","codextray-cli-"+Version,"bin","codex.exe"));
            foreach(var scope in new[]{EnvironmentVariableTarget.Process,EnvironmentVariableTarget.User,EnvironmentVariableTarget.Machine})
                try { add(Environment.GetEnvironmentVariable("CODEX_CLI_PATH",scope)); } catch {}
            string local=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            add(Path.Combine(local,".local","bin","codex.exe"));
            foreach(string d in (Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator))
                try{if(!string.IsNullOrWhiteSpace(d))add(Path.Combine(d.Trim('"'),"codex.exe"));}catch{}
            string npm=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"npm","node_modules","@openai");
            foreach(string root in new[]{Path.Combine(npm,"codex-win32-x64"),Path.Combine(npm,"codex","node_modules","@openai","codex-win32-x64"),Path.Combine(npm,"codex")})
                add(Path.Combine(root,"vendor","x86_64-pc-windows-msvc","bin","codex.exe"));
            int inspected=0;
            foreach(string exe in candidates)
            {
                if (!IsCompleteLayout(exe)) continue;
                if (++inspected>8) break;
                if (VerifyPinnedLayout(exe)) return exe;
            }
            return null;
        }

        internal static bool IsSafeArchiveEntry(string entry)
        {
            if (string.IsNullOrWhiteSpace(entry) || entry.StartsWith("/",StringComparison.Ordinal) ||
                entry.IndexOfAny(new[]{'\\',':','\0'})>=0) return false;
            foreach(string part in entry.TrimEnd('/').Split('/'))
                if (part==".."||part=="."||part==""||part.TrimEnd(' ','.')!=part) return false;
            return entry=="codex-package.json" || entry.StartsWith("bin/",StringComparison.Ordinal) ||
                entry.StartsWith("codex-path/",StringComparison.Ordinal) || entry.StartsWith("codex-resources/",StringComparison.Ordinal);
        }

        private static bool AllowedDownloadHost(Uri uri)
        {
            return uri!=null && uri.Scheme=="https" &&
                (uri.Host.Equals("github.com",StringComparison.OrdinalIgnoreCase) ||
                 uri.Host.Equals("release-assets.githubusercontent.com",StringComparison.OrdinalIgnoreCase) ||
                 uri.Host.Equals("objects.githubusercontent.com",StringComparison.OrdinalIgnoreCase));
        }

        private static void Download(string file,Action<string> log)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request=(HttpWebRequest)WebRequest.Create(Url);
            request.UserAgent="CodexTray/2.1.0";request.Timeout=30000;request.ReadWriteTimeout=30000;
            request.AllowAutoRedirect=true;
            using(var response=(HttpWebResponse)request.GetResponse())
            {
                if (!AllowedDownloadHost(response.ResponseUri) || response.StatusCode!=HttpStatusCode.OK ||
                    (response.ContentLength>=0&&response.ContentLength!=ArchiveBytes))throw new IOException("unexpected package response");
                using(var input=response.GetResponseStream())
                using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    byte[] buf=new byte[128*1024];long total=0;int last=-10,n;
                    while((n=input.Read(buf,0,buf.Length))>0)
                    {
                        total+=n;if(total>ArchiveBytes)throw new IOException("package length");
                        output.Write(buf,0,n);
                        int pct=(int)(total*100/ArchiveBytes);
                        if(pct-last>=10 && log!=null){last=pct;log(Loc.T("Официальный CLI Codex: ","Official Codex CLI: ","Офіційний CLI Codex: ")+pct+"%");}
                    }
                    if(total!=ArchiveBytes)throw new IOException("package length");
                }
            }
            if (!string.Equals(HashFile(file),ArchiveSHA,StringComparison.OrdinalIgnoreCase)) throw new IOException("package checksum");
        }

        private static string RunTar(string args,int timeout,int maxOutput)
        {
            string tar=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"tar.exe");
            if(!File.Exists(tar))throw new IOException("tar unavailable");
            var psi=new ProcessStartInfo(tar,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            var text=new StringBuilder();bool tooBig=false;
            using(var p=Process.Start(psi))
            {
                if(p==null)throw new IOException("tar launch");
                p.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e)
                {
                    if(e.Data==null)return;lock(text){if(text.Length+e.Data.Length+1>maxOutput)tooBig=true;else text.AppendLine(e.Data);}
                };
                p.ErrorDataReceived+=delegate{};
                p.BeginOutputReadLine();p.BeginErrorReadLine();
                if(!p.WaitForExit(timeout)){try{p.Kill();}catch{}throw new IOException("tar timeout");}
                p.WaitForExit();
                lock(text){if(p.ExitCode!=0||tooBig)throw new IOException("tar failed");return text.ToString();}
            }
        }

        private static string Q(string value){return "\""+value+"\"";} // paths are verified and contain no quotes
        internal static bool ValidateListing(string list,string verbose)
        {
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string line in list.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
                if(!IsSafeArchiveEntry(line)||!names.Add(line.TrimEnd('/')))return false;
            if(names.Count!=52 || !names.Contains("bin/codex.exe") || !names.Contains("codex-package.json"))return false;
            int count=0;
            foreach(string line in verbose.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
            { if(line[0]!='-'&&line[0]!='d')return false; count++; }
            return count==names.Count;
        }

        internal static string Provision(string home,Func<bool> authorized,Action<string> log)
        {
            if(string.IsNullOrEmpty(home)||authorized==null||!authorized())return null;
            lock(Gate)
            {
                string packages=null,stage=null,archive=null;
                try
                {
                    packages=Path.GetFullPath(Path.Combine(home,"packages"));
                    string destination=Path.Combine(packages,"codextray-cli-"+Version);
                    string exe=Path.Combine(destination,"bin","codex.exe");
                    if(VerifyPinnedLayout(exe))return exe;
                    if(Directory.Exists(destination))return null; // never overwrite an existing unknown package
                    if(new DriveInfo(Path.GetPathRoot(packages)).AvailableFreeSpace<1800000000L)throw new IOException("disk space");
                    Directory.CreateDirectory(packages);
                    if((File.GetAttributes(packages)&FileAttributes.ReparsePoint)!=0)throw new IOException("package directory is a reparse point");
                    string nonce=Guid.NewGuid().ToString("N");
                    stage=Path.Combine(packages,"codextray-cli-stage-"+nonce);
                    archive=Path.Combine(packages,"codextray-cli-download-"+nonce+".tar.gz");
                    if(!authorized())return null;
                    long previous,now=CodexMonitor.NowEpoch();
                    if(LastDownload.TryGetValue(home,out previous)&&now-previous<900)return null;
                    LastDownload[home]=now;
                    Download(archive,log);
                    if(!authorized())return null;
                    string list=RunTar("-tf "+Q(archive),30000,32768);
                    string verbose=RunTar("-tvf "+Q(archive),30000,65536);
                    if(!ValidateListing(list,verbose))throw new IOException("package listing");
                    Directory.CreateDirectory(stage);
                    RunTar("-xf "+Q(archive)+" -C "+Q(stage),180000,32768);
                    string extracted=Path.Combine(stage,"bin","codex.exe");
                    if(!VerifyPinnedLayout(extracted))throw new IOException("CLI checksum");
                    if(!authorized())return null;
                    Directory.Move(stage,destination);stage=null;
                    return exe;
                }
                catch { if(log!=null)log(Loc.T("Не удалось подготовить официальный CLI; повтор не запущен [Q03]","Official CLI setup failed; not retrying blindly [Q03]","Не вдалося підготувати офіційний CLI; повтор не розпочато [Q03]"));return null; }
                finally
                {
                    try{if(archive!=null&&File.Exists(archive))File.Delete(archive);}catch{}
                    // Only delete our new, hash-verified extraction directory, never a user's folder.
                    try{if(stage!=null&&packages!=null&&Directory.Exists(stage)&&
                        Path.GetFullPath(stage).StartsWith(packages+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&
                        Path.GetFileName(stage).StartsWith("codextray-cli-stage-",StringComparison.Ordinal)&&
                        (new DirectoryInfo(stage).Attributes&FileAttributes.ReparsePoint)==0)Directory.Delete(stage,true);}catch{}
                }
            }
        }
    }
}
