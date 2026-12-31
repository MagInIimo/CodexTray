using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.IO;
using System.Text;
using System.Threading;

namespace CodexTray
{
    // An allowlisted troubleshooting recorder, not a general-purpose application log.
    // No HTTP, clipboard, databases, screenshots, command execution or support auto-send.
    internal static class DiagnosticExport
    {
        private const int MaxEvents=192, MaxJournalBytes=65536, MaxTags=128;
        private static readonly object Sync=new object(), Disk=new object();
        private static readonly Dictionary<string,string> Aliases=new Dictionary<string,string>(StringComparer.Ordinal);
        private static readonly Dictionary<string,string> LastGate=new Dictionary<string,string>(StringComparer.Ordinal);
        private static readonly Queue<string> Recent=new Queue<string>(), Pending=new Queue<string>();
        private static readonly ConditionalWeakTable<string,object> Issued=new ConditionalWeakTable<string,object>();
        // Alias scope, random per process; unrelated to the machine/account and never used for identification.
        private static readonly string Run=Guid.NewGuid().ToString("N").Substring(0,8);
        private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        private static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        private static readonly char[] Separators={' ', ';', ','};
        private static readonly HashSet<string> Codes=Set("APP_START POLL_ERROR POLL_GATE TARGET_GATE MANUAL_GATE DISPATCH_START DISPATCH_RESULT PHASES DRAFT_PROBE DAEMON_RESULT RECEIPT EXPORT");
        private static readonly HashSet<string> Gates=Set("BatchInProgress DialogOpen PromptEditorOpen AutoDisabled QuotaNotAuthorized EvaluateTargets BusyOrEditing NoIdleSelectedTarget Requested TransportBackoff Working RecipientNotEligible WindowNotDue AlreadyAttemptedOrPending Ready");
        private static readonly HashSet<string> QuotaReasons=Set("Authorized MissingOrStale WorkspaceBlocked SpendControl MalformedPermission PrimaryExhausted WeeklyExhausted ServerDenied MissingAuthorization");
        private static readonly HashSet<string> Reasons=Set("PollException D01 D02 D03 D04 D05 D06 D07 D08 D09 InvalidChat WindowNotVerified ComposerNotUnique ActiveChatNotVerified SendActionNotUnique Verified ComposerBusy DraftOrAttachmentNotReady ComposerNotVerified ChatStateUnreadable WindowNotUnique ChatNotOpened RouteNotVerified WindowNotActivated ChatChanged Unknown");
        private static readonly HashSet<string> Outcomes=Set("Incomplete TargetNotFound InitialQuotaUnavailable InitialEligibilityDenied DraftNotVerified DaemonUnavailable TargetChangedOrUnavailable TurnChanged ReceiptLogUnavailable MessageTooLong ReservationSaveFailed ReservationDenied NotSubmitted Confirmed ReceiptUnconfirmed");
        private static readonly HashSet<string> States=Set("Idle Working Limit5h LongLimit Completed Aborted OldLimit ReadyAfterLimit Unknown Empty Occupied");
        private static readonly HashSet<string> PhaseNames=new HashSet<string>(Enum.GetNames(typeof(DispatchPhase)),StringComparer.Ordinal);
        private static readonly IDictionary<string,HashSet<string>> Keys=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal){
            {"APP_START",Set("version")},{"POLL_ERROR",Set("reason")},{"POLL_GATE",Set("gate selected quota")},
            {"TARGET_GATE",Set("target state limit retry gate")},{"MANUAL_GATE",Set("gate count")},
            {"DISPATCH_START",Set("target automatic")},{"DISPATCH_RESULT",Set("target result outcome transport elapsedMs")},
            {"PHASES",Set("target phase elapsedMs")},{"DRAFT_PROBE",Set("target state reason waiting")},
            {"DAEMON_RESULT",Set("target result")},{"RECEIPT",Set("target saved")},{"EXPORT",Set("result")}
        };
        private static bool persistent,scheduled;
        private static Timer flushTimer;
#if DIAGNOSTIC_TESTS
        private static string testRoot;
        internal static void UseTestDirectory(string dir) { testRoot=Path.GetFullPath(dir); }
        internal static void FlushTestEvents() { FlushPending(null); }
#endif
        private static HashSet<string> Set(string words) { return new HashSet<string>(words.Split(' '),StringComparer.Ordinal); }
        private static void Push(Queue<string> queue,string item,int max) { while(queue.Count>=max)queue.Dequeue();queue.Enqueue(item); }
        internal static string TargetTag(string id)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>160)return "Unknown";
            lock(Sync){string tag;if(Aliases.TryGetValue(id,out tag))return tag;if(Aliases.Count>=MaxTags)return "Unknown";
                tag="T"+(Aliases.Count+1).ToString(Inv);Aliases.Add(id,tag);return tag;}
        }
        private static string Number(string v,long min,long max)
        {
            if(v.Length==0||v.Length>13)return null;
            for(int i=0;i<v.Length;i++)if(v[i]<'0'||v[i]>'9')return null;
            long n;if(!long.TryParse(v,NumberStyles.None,Inv,out n)||n<min||n>max)return null;
            return n.ToString(Inv);
        }
        private static string Field(string k,string v)
        {
            switch(k){
                case "version":
                    Version vers;
                    if(v.Length>16||!Version.TryParse(v,out vers)||vers.Major<0||vers.Major>99||vers.Minor<0||vers.Minor>999||vers.Build<0||vers.Build>9999||vers.Revision>9999)return null;
                    return vers.ToString();
                case "selected":case "count":return Number(v,0,10000);
                case "elapsedMs": return Number(v,0,86400000);
                case "retry":return v=="unknown"?v:Number(v,946684800L,4102444800L);
                case "target":if(v=="Unknown")return v;
                    if(v.Length<2||v[0]!='T')return null;string ix=Number(v.Substring(1),1,MaxTags);return ix==null?null:"T"+ix;
                case "gate":return Gates.Contains(v)?v:null;
                case "state":return States.Contains(v)?v:null;
                case "reason":return Reasons.Contains(v)?v:null;
                case "quota":return QuotaReasons.Contains(v)?v:null;
                case "outcome":return Outcomes.Contains(v)?v:null;
                case "phase":return PhaseNames.Contains(v)?v:null;
                case "transport":return v=="NotSubmitted"||v=="Accepted"||v=="Uncertain"?v:null;
                case "result":return v=="Exception"||v=="Unavailable"||v=="Ready"||v=="Saved"?v:null;
                case "limit":case "waiting":case "saved":case "automatic":return v=="True"||v=="False"?v:null;
                default:return null;
            }
        }
        private static string CleanFields(string code,string raw,out string target)
        {
            target=null;
            if(code==null||!Codes.Contains(code)||string.IsNullOrEmpty(raw)||raw.Length>300)return null;
            string[] parts=raw.Split(Separators,StringSplitOptions.RemoveEmptyEntries);
            if(parts.Length==0||parts.Length>8)return null;
            var used=new HashSet<string>(StringComparer.Ordinal);var filtered=new List<string>(parts.Length);
            for(int i=0;i<parts.Length;i++){
                string part=parts[i];int pos=part.IndexOf('=');
                if(pos<1||pos==part.Length-1||part.IndexOf('=',pos+1)>=0)return null;
                string k=part.Substring(0,pos);
                if(!Keys[code].Contains(k)||!used.Add(k))return null;
                string v=Field(k,part.Substring(pos+1));if(v==null)return null;
                if(k=="target")target=v;filtered.Add(k+"="+v);
            }
            return string.Join(" ",filtered.ToArray());
        }
        private static string Stamp() { return DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",Inv); }
        internal static void Note(string code,string fields)
        {
            // Diagnostics may never interrupt the owner's send. This method does no disk I/O.
            try {
                string target;string clean=CleanFields(code,fields,out target);if(clean==null)return;
                lock(Sync){
                    if(code=="APP_START")persistent=true; // Only the normal app startup emits this; previews/offline checks stay memory-only.
                    if(code=="POLL_GATE"||code=="TARGET_GATE"||code=="POLL_ERROR"){
                        string key=code+":"+(target??"");string last;
                        if(LastGate.TryGetValue(key,out last)&&last==clean)return;
                        LastGate[key]=clean;if(code=="POLL_ERROR")LastGate.Remove("POLL_GATE:");else if(code=="POLL_GATE")LastGate.Remove("POLL_ERROR:");
                    }
                    string line=Stamp()+"|"+Run+"|"+code+"|"+clean;Push(Recent,line,MaxEvents);
                    if(!persistent)return;
                    Push(Pending,line,MaxEvents);
                    if(!scheduled){
                        if(flushTimer==null)flushTimer=new Timer(FlushPending,null,Timeout.Infinite,Timeout.Infinite);
                        scheduled=true;flushTimer.Change(1500,Timeout.Infinite);
                    }
                }
            }catch{}
        }
        private static bool ExactTime(string raw,bool millis,out string value) {
            value=null;DateTime dt;string fmt=millis?"yyyy-MM-ddTHH:mm:ss.fffZ":"yyyy-MM-ddTHH:mm:ssZ";
            if(!DateTime.TryParseExact(raw,fmt,Inv,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out dt))return false;
            value=dt.ToString(fmt,Inv);return true;
        }
        private static bool Hex8(string s) {
            if(s==null||s.Length!=8)return false;foreach(char c in s)if(!(c>='0'&&c<='9')&&!(c>='a'&&c<='f'))return false;return true;
        }
        private static string CleanEvent(string line) {
            if(line==null||line.Length>380)return null;string[] a=line.Split('|');string time,target;
            if(a.Length!=4||!ExactTime(a[0],true,out time)||!Hex8(a[1]))return null;
            string fields=CleanFields(a[2],a[3],out target);return fields==null?null:time+"|"+a[1]+"|"+a[2]+"|"+fields;
        }
        private static string CleanTiming(string line) {
            if(line==null||line.Length>1800)return null;string[] p=line.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);string time;
            if(p.Length<3||p.Length>49||!ExactTime(p[0],false,out time))return null;
            long last=0;bool eligible=false;string final=null;
            var normalized=new List<string>();normalized.Add(time);
            for(int i=1;i<p.Length;i++){
                string[] parts=p[i].Split('=');if(parts.Length!=2||!PhaseNames.Contains(parts[0]))return null;
                string ms=Number(parts[1],last,86400000);if(ms==null)return null;
                last=long.Parse(ms,Inv);final=parts[0];if(final=="Eligible")eligible=true;
                normalized.Add(final+"="+ms);
            }
            return eligible&&final=="Done"?string.Join(" ",normalized.ToArray()):null;
        }
        private static string LocalPath(string name,bool checkLeaf)
        {
            if(string.IsNullOrEmpty(name)||!Path.IsPathRooted(name))throw new IOException("Local path required.");
            string full=Path.GetFullPath(name),root=Path.GetPathRoot(full);
            if(root==null||root.Length!=3||root[1]!=':'||full.IndexOf(':',2)>=0||name.StartsWith(@"\\",StringComparison.Ordinal)||
               (new DriveInfo(root)).DriveType==DriveType.Network)throw new IOException("Local drive required.");
            string tail=full.Substring(root.Length);
            foreach(string part in tail.Split(Path.DirectorySeparatorChar)){
                if(part.Length==0||part.EndsWith(".",StringComparison.Ordinal)||part.EndsWith(" ",StringComparison.Ordinal))throw new IOException("Invalid file name.");
                string dev=part.Split('.')[0].ToUpperInvariant();
                if(dev=="CON"||dev=="NUL"||dev=="PRN"||dev=="AUX"||dev=="CLOCK$"||
                  (dev.Length==4&&(dev.StartsWith("COM",StringComparison.Ordinal)||dev.StartsWith("LPT",StringComparison.Ordinal))&&char.IsDigit(dev[3])))throw new IOException("Reserved file name.");
            }
            string partPath=checkLeaf?full:Path.GetDirectoryName(full);
            while(!string.IsNullOrEmpty(partPath)&&partPath.Length>root.Length){
                try{if((File.GetAttributes(partPath)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked locations are not used.");}
                catch(FileNotFoundException){} catch(DirectoryNotFoundException){}
                partPath=Path.GetDirectoryName(partPath);
            }
            return full;
        }
        private static string JournalFile() {
#if DIAGNOSTIC_TESTS
            if(testRoot!=null)return LocalPath(Path.Combine(testRoot,"dispatch-diagnostics-v1.log"),true);
#endif
            return LocalPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexTray","dispatch-diagnostics-v1.log"),true);
        }
        private static string TimingFile() {
#if DIAGNOSTIC_TESTS
            if(testRoot!=null)return LocalPath(Path.Combine(testRoot,"dispatch-timing.log"),true);
#endif
            // This is the app's one metadata-only timing file, not any Codex logs or configuration file.
            return LocalPath(Path.Combine(Path.GetDirectoryName(AppConfig.GetConfigPath()),"dispatch-timing.log"),true);
        }
        private static List<string> Tail(string file,Func<string,string> clean,int limit) {
            var result=new Queue<string>();
            try{
                using(var fs=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    long n=fs.Length;long offset=Math.Max(0,n-MaxJournalBytes);fs.Position=offset;
                    byte[] data=new byte[(int)(n-offset)];int at=0;
                    while(at<data.Length){int read=fs.Read(data,at,data.Length-at);if(read<1)break;at+=read;}
                    // Decode only complete bounded records. Rebuild accepted lines from allowlisted fields.
                    int start=0;if(offset>0){while(start<at&&data[start]!=10)start++;start++;}
                    for(int i=start;i<at;i++)if(data[i]==10){
                        int len=i-start;if(len>0&&data[i-1]==13)len--;
                        if(len>0&&len<=1800)try{
                            string input=Utf8.GetString(data,start,len);
                            if(start==0&&offset==0&&input.Length>0&&input[0]=='\ufeff')input=input.Substring(1);
                            string safe=clean(input);if(safe!=null)Push(result,safe,limit);
                        }catch(DecoderFallbackException){}
                        start=i+1;
                    }
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return new List<string>(result);
        }
        private static void AtomicWrite(string full,string content,bool restrictedDirectory) {
            string folder=Path.GetDirectoryName(full);
            if(restrictedDirectory)Directory.CreateDirectory(folder);
            LocalPath(full,true);
            string tmp=Path.Combine(folder,".codextray-"+Guid.NewGuid().ToString("N")+".tmp");
            try{
                using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(fs,Utf8)){writer.Write(content);writer.Flush();fs.Flush(true);}
                // Normal reports use create-new semantics even if another file appears after the picker closes.
                if(restrictedDirectory && File.Exists(full))File.Replace(tmp,full,null);else File.Move(tmp,full);
            }finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch{}}
        }
        private static void FlushPending(object unused) {
            try { lock(Disk){
                string[] rows;lock(Sync){rows=Pending.ToArray();Pending.Clear();scheduled=false;}
                if(rows.Length==0)return;
                string file=JournalFile();var old=Tail(file,CleanEvent,MaxEvents);old.AddRange(rows);
                int start=old.Count,size=0,count=0;
                while(start>0&&count<MaxEvents){int next=old[start-1].Length+2;if(size+next>MaxJournalBytes)break;size+=next;start--;count++;}
                var b=new StringBuilder(size);for(int i=start;i<old.Count;i++)b.Append(old[i]).Append("\r\n");
                AtomicWrite(file,b.ToString(),true);
            }} catch { /* The in-memory ring remains available even if disk history is unavailable. */ }
        }
        private static string Flag(bool x){return x?"yes":"no";}
        private static string Tri(bool? x){return x.HasValue?Flag(x.Value):"unknown";}
        private static string Within(int value,int low,int high){return value>=low&&value<=high?value.ToString(Inv):"unknown";}
        private static string Language(string s){
            return s=="auto"||s=="ru"||s=="en"||s=="uk"||s=="es"||s=="pt-br"||s=="de"||s=="fr"?s:"unknown";
        }
        private static string DriveLabel(string s) {
            if(string.IsNullOrWhiteSpace(s))return "unknown";
            s=s.Trim();if(s.StartsWith(@"\\?\",StringComparison.Ordinal) && s.Length>=7 && s[5]==':')s=s.Substring(4);
            if(s.StartsWith(@"\\",StringComparison.Ordinal)||s.StartsWith("//",StringComparison.Ordinal))return "nonlocal";
            if(s.Length<3||s[1]!=':'||(s[2]!='\\'&&s[2]!='/'))return "unknown";
            char d=char.ToUpperInvariant(s[0]);return d>='A'&&d<='Z'?d+":":"unknown";
        }
        private static string Pct(double? n) {return n.HasValue&&!double.IsNaN(n.Value)&&n.Value>=0&&n.Value<=100?n.Value.ToString("0.##",Inv):"unknown";}
        private static string SafeState(ThreadStateKind s) {string name=Enum.GetName(typeof(ThreadStateKind),s);return name!=null&&States.Contains(name)?name:"Unknown";}
        internal static string QuotaGate(CodexSnapshot snap,bool allowCredits,long now)
        {
            if(CodexMonitor.CanDispatch(snap,allowCredits,now))return "Authorized";
            if(snap==null||!snap.QuotaObservedEpoch.HasValue||snap.QuotaObservedEpoch.Value>now||now-snap.QuotaObservedEpoch.Value>90)return "MissingOrStale";
            if(snap.WorkspaceSpendBlocked)return "WorkspaceBlocked";
            if(snap.SpendControlReached==true)return "SpendControl";
            if(snap.OrdinaryPermissionMalformed)return "MalformedPermission";
            if(snap.LiveSecondaryUsed==100)return "WeeklyExhausted";
            if(snap.LivePrimaryUsed==100)return "PrimaryExhausted";
            if(snap.OrdinaryUsageAllowed==false)return "ServerDenied";
            return "MissingAuthorization";
        }
        private static string Epoch(long? n){return n.HasValue?(Number(n.Value.ToString(Inv),946684800L,4102444800L)??"unknown"):"unknown";}
        internal static string Snapshot(AppConfig cfg,CodexSnapshot snap,string codexExe)
        {
            // Pure projection in memory on the UI thread, not a serialization of either input.
            var b=new StringBuilder();b.AppendLine("CodexTray / local diagnostics v1");
            b.AppendLine("UTC="+Stamp());b.AppendLine("App="+typeof(DiagnosticExport).Assembly.GetName().Version+
                " Windows="+Environment.OSVersion.Version+" Process64="+Flag(Environment.Is64BitProcess)+" OS64="+Flag(Environment.Is64BitOperatingSystem));
            b.AppendLine("CLI_location_known="+Flag(!string.IsNullOrWhiteSpace(codexExe))+" CLI_drive="+DriveLabel(codexExe)+" (not a daemon health check)");
            try{
                if(cfg==null)b.AppendLine("Settings=unavailable");
                else b.AppendLine("Auto="+Flag(cfg.AutoEnabled)+" LimitOnly="+Flag(cfg.OnlyOnLimit)+" CreditsOptIn="+Flag(cfg.AllowCredits)+
                    " PerChat="+Flag(cfg.UsePerChatMessages)+" DelaySeconds="+Within(cfg.BufferSec,0,86400)+
                    " PollMs="+Within(cfg.IntervalMs,1,3600000)+" Language="+Language(cfg.Language)+
                    " HomeMode="+(string.IsNullOrWhiteSpace(cfg.CodexHomePath)?"auto":"custom")+" ConfiguredHomeDrive="+DriveLabel(cfg.CodexHomePath));
                if(snap==null)b.AppendLine("Observation=unavailable");
                else{
                    long epoch=(long)(DateTime.UtcNow-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;
                    string age="unknown";if(snap.QuotaObservedEpoch.HasValue&&snap.QuotaObservedEpoch.Value>=946684800L&&snap.QuotaObservedEpoch.Value<=epoch)
                        age=Math.Min(86401L,epoch-snap.QuotaObservedEpoch.Value).ToString(Inv);
                    b.AppendLine("DispatchQuotaGate="+QuotaGate(snap,cfg!=null&&cfg.AllowCredits,epoch));
                    b.AppendLine("PrimaryResetEpoch="+Epoch(snap.LivePrimaryReset)+" WeeklyResetEpoch="+Epoch(snap.LiveSecondaryReset)+
                        " ObservedResetWindowEpoch="+Epoch(snap.ObservedResetWindowEpoch)+" ObservedResetAtEpoch="+Epoch(snap.ObservedResetAtEpoch));
                    b.AppendLine("QuotaSampleAgeSeconds="+age+" (86401=over one day; unknown is not a zero balance)");
                    b.AppendLine("Observed5hUsedPct="+(age=="unknown"?"unknown":Pct(snap.LivePrimaryUsed))+" ObservedWeeklyUsedPct="+(age=="unknown"?"unknown":Pct(snap.LiveSecondaryUsed))+" (observation only, not current authorization)");
                    b.AppendLine("ActiveHomeDrive="+DriveLabel(snap.ActiveCodexHome)+" KnownHomeCount="+(snap.KnownCodexHomes==null?"unknown":Within(snap.KnownCodexHomes.Count,0,10000)));
                    b.AppendLine("HasPrimaryWindow="+Flag(snap.HasPrimaryQuota)+" HasWeeklyWindow="+Flag(snap.HasSecondaryQuota)+
                        " OrdinaryAllowed="+Tri(snap.OrdinaryUsageAllowed)+" SpendControlReached="+Tri(snap.SpendControlReached)+
                        " WorkspaceSpendBlocked="+Flag(snap.WorkspaceSpendBlocked)+" WeeklyBlocked="+Flag(snap.WeeklyBlocked)+
                        " LimitReported="+Flag(snap.ReportedRateLimitReached)+" PermissionMalformed="+Flag(snap.OrdinaryPermissionMalformed));
                    string r=snap.EmptyReason;string empty=r==""?"none":r=="no_folder"||r=="no_sessions"||r=="no_limits"?r:"unknown";
                    b.AppendLine("ObservationReason="+empty);
                }
                List<string> ids=cfg==null?null:cfg.SelectedThreadIds;
                b.AppendLine("SelectedCount="+(ids==null?"unknown":Within(ids.Count,0,10000)));
                if(ids!=null){
                    int count=Math.Min(ids.Count,32);
                    for(int i=0;i<count;i++){
                        string id=ids[i];ThreadInfo found=null;
                        if(!string.IsNullOrEmpty(id)&&snap!=null&&snap.Threads!=null){
                            int n=Math.Min(4096,snap.Threads.Count);
                            for(int j=0;j<n;j++){var ti=snap.Threads[j];if(ti!=null&&string.Equals(ti.Id,id,StringComparison.Ordinal)){found=ti;break;}}
                        }
                        b.AppendLine("Selected "+TargetTag(id)+" state="+(found==null?"NotInSample":SafeState(found.State))+
                            (found==null?"":" inProgress="+Flag(found.InProgress)+" hitLimit="+Flag(found.HitLimit)+" retry="+(found.RetryEpoch.HasValue?(Number(found.RetryEpoch.Value.ToString(Inv),946684800L,4102444800L)??"unknown"):"unknown")));
                    }
                    if(ids.Count>count)b.AppendLine("Selection sample truncated at 32.");
                }
            }catch{b.AppendLine("Partial snapshot: observation changed while collecting.");}
            b.AppendLine("Privacy: no chat titles or text, screenshots, tokens, balances, account IDs, hostnames or filesystem paths.");
            string s=b.ToString();lock(Sync){Issued.Add(s,new object());}return s;
        }
        internal static void WriteReport(string destination,string snapshot)
        {
            if(string.IsNullOrEmpty(snapshot))throw new ArgumentException("Expected a diagnostic snapshot.");
            // Only project a string generated by Snapshot(). Arbitrary caller text must never enter a report.
            lock(Sync){object provenance;if(!Issued.TryGetValue(snapshot,out provenance))throw new ArgumentException("Expected a generated diagnostic snapshot.");}
            string file=LocalPath(destination,true);if(!string.Equals(Path.GetExtension(file),".txt",StringComparison.OrdinalIgnoreCase))throw new IOException("Choose a local .txt file.");
            List<string> history=new List<string>(),timings=new List<string>();
            try{lock(Disk){history=Tail(JournalFile(),CleanEvent,MaxEvents);}}catch{}
            try{timings=Tail(TimingFile(),CleanTiming,24);}catch{}
            var b=new StringBuilder(snapshot);b.AppendLine();b.AppendLine("Events (UTC | ephemeral run | category | structured fields). T1, T2 are valid only within one run.");
            string[] recent;lock(Sync){recent=Recent.ToArray();}
            var known=new HashSet<string>(history,StringComparer.Ordinal);foreach(string s in recent)if(known.Add(s))history.Add(s);
            for(int i=Math.Max(0,history.Count-MaxEvents);i<history.Count;i++)b.AppendLine(history[i]);
            if(history.Count==0)b.AppendLine("(no observations)");
            b.AppendLine();b.AppendLine("Dispatch phases (elapsed milliseconds per attempt; eligible attempts only, max 24).");
            foreach(string t in timings)b.AppendLine(t);if(timings.Count==0)b.AppendLine("(no valid timing samples)");
            b.AppendLine();b.AppendLine("Accepted is not a receipt. Confirmed means a matching receipt was observed; Unconfirmed is not safe to resend blindly.");
            b.AppendLine("D01–D09: local destination, profile, route or draft verification failed. Unknown means insufficient evidence.");
            b.AppendLine("No report is sent automatically. Review this file before sharing it.");
            AtomicWrite(file,b.ToString(),false);
        }
    }
}
