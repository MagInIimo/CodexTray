using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;

namespace CodexTray {
    // All artifacts and all inputs are synthetic and isolated. No production config/history access.
    internal static class DiagnosticExportChecks {
        static int assertions;
        static void Check(bool ok,string label){assertions++;if(!ok)throw new Exception(label);}
        static void Has(string s,string v){Check(s.Contains(v),"missing "+v);}
        static void Not(string s,string v){Check(!s.Contains(v),"unexpected "+v);}
        static int Occurs(string s,string value){int n=0,at=0;while((at=s.IndexOf(value,at,StringComparison.Ordinal))>=0){n++;at+=value.Length;}return n;}
        static bool Throws(Action f){try{f();return false;}catch{return true;}}
        [STAThread] public static int Main(string[] args) {
            var dir=Path.GetFullPath(args[0]); string journal=Path.Combine(dir,"dispatch-diagnostics-v1.log"),timing=Path.Combine(dir,"dispatch-timing.log");
            string output=Path.Combine(dir,"safe.txt"), output2=Path.Combine(dir,"cap.txt"), secret="PRIVATE_CANARY_4159";
            DiagnosticExport.UseTestDirectory(dir);
            var cfg=new AppConfig {MemoryOnly=true,AutoEnabled=true,OnlyOnLimit=true,AllowCredits=false,UsePerChatMessages=true,BufferSec=10,Language="pt-br",CodexHomePath=@"E:\PRIVATE_CANARY_4159\codex"};
            cfg.SetCommonMessage(secret+" prompt");cfg.SelectedThreadIds.Add(secret+"-thread");cfg.SelectedThreadIds.Add(secret+"-missing-target");
            var snap=new CodexSnapshot{PlanType=secret,ActiveCodexHome=@"C:\PRIVATE_CANARY_4159\profile",EmptyReason=secret,CreditBalance=9876543.21m,QuotaObservedEpoch=1760000000,LivePrimaryUsed=22.5,LiveSecondaryUsed=null,KnownCodexHomes=new List<string>{secret}};
            snap.Threads.Add(new ThreadInfo{Id=cfg.SelectedThreadIds[0],Title=secret,Project=secret,FilePath=secret,ErrorMessage=secret,State=ThreadStateKind.ReadyAfterLimit,RetryEpoch=1760000123,HitLimit=true});
            long now=1798646763;
            var blocked=new CodexSnapshot{QuotaObservedEpoch=now-8,OrdinaryUsageAllowed=false,LivePrimaryUsed=100,LiveSecondaryUsed=16,LivePrimaryReset=1798649994};
            Check(DiagnosticExport.QuotaGate(blocked,false,now)=="PrimaryExhausted","reported primary quota blocks dispatch");
            Check(!CodexMonitor.CanDispatch(blocked,false,now),"no dispatch before reset");
            Check(DiagnosticExport.QuotaGate(blocked,false,now+3232)=="MissingOrStale","elapsed reset not authorization");
            blocked.QuotaObservedEpoch=now+3232;blocked.OrdinaryUsageAllowed=true;blocked.LivePrimaryUsed=0;
            Check(DiagnosticExport.QuotaGate(blocked,false,now+3232)=="Authorized","verified reset");
            blocked.WorkspaceSpendBlocked=true;
            Check(DiagnosticExport.QuotaGate(blocked,false,now+3232)=="WorkspaceBlocked","workspace policy takes priority");
            blocked.WorkspaceSpendBlocked=false;blocked.OrdinaryUsageAllowed=false;blocked.LiveSecondaryUsed=100;
            Check(DiagnosticExport.QuotaGate(blocked,false,now+3232)=="WeeklyExhausted","weekly exhaustion");
            File.WriteAllText(timing,"2026-12-30T15:00:00Z Poll=0 Eligible=8 Done=98\r\n"+
                "2026-12-30T15:00:00Z Poll=7 Eligible=8 "+secret+"=9 Done=10\r\n"+
                "2026-12-30T15:00:00Z Poll=7 Eligible=8 Done=0\r\n"+
                "2026-12-30T15:00:00Z Poll=8 Done=12\r\n",new UTF8Encoding(false));
            File.WriteAllText(journal,"2026-12-30T15:00:01.000Z|12abcdef|POLL_GATE|gate=AutoDisabled\r\n"+
                "2026-12-30T15:00:02.000Z|12abcdef|POLL_GATE|gate="+secret+"\r\n"+
                "MALFORMED "+secret+"\r\n",new UTF8Encoding(false));
            var tag=DiagnosticExport.TargetTag(cfg.SelectedThreadIds[0]);Check(tag=="T1","alias");Check(tag==DiagnosticExport.TargetTag(cfg.SelectedThreadIds[0]),"stable within run");Check(DiagnosticExport.TargetTag(null)=="Unknown","null alias");
            DiagnosticExport.Note("APP_START","version=2.1.7");DiagnosticExport.Note("TARGET_GATE","target="+tag+" state=ReadyAfterLimit limit=True retry=1760000123 gate=WindowNotDue");
            DiagnosticExport.Note("DRAFT_PROBE","target="+tag+" state=Unknown reason=D01 waiting=True"); DiagnosticExport.Note("DISPATCH_RESULT","target="+tag+" outcome=ReceiptUnconfirmed elapsedMs=203");
            DiagnosticExport.Note("DISPATCH_RESULT","target="+tag+" transport=Accepted");
            DiagnosticExport.Note("POLL_ERROR","reason=PollException");DiagnosticExport.Note("RECEIPT","target="+tag+" saved=True");
            var watch=Stopwatch.StartNew();for(int i=0;i<10000;i++)DiagnosticExport.Note("POLL_GATE","gate=EvaluateTargets selected=2");watch.Stop();
            DiagnosticExport.Note("POLL_GATE","gate="+secret);DiagnosticExport.Note(secret,"gate=Ready");DiagnosticExport.Note("DRAFT_PROBE","target="+tag+" reason="+secret);
            DiagnosticExport.Note("TARGET_GATE","target="+tag+" gate=Ready title="+secret);DiagnosticExport.Note("DISPATCH_RESULT","target="+tag+" elapsedMs="+secret);
            DiagnosticExport.Note("POLL_GATE","gate=Ready\r\n"+secret);DiagnosticExport.Note("RECEIPT","target=T9999 saved=True");
            DiagnosticExport.FlushTestEvents();
            string snapshot=DiagnosticExport.Snapshot(cfg,snap,@"E:\PRIVATE_CANARY_4159\bin\codex.exe");
            Not(snapshot,secret);Not(snapshot,"9876543"); Has(snapshot,"ConfiguredHomeDrive=E:");Has(snapshot,"CLI_drive=E:");Has(snapshot,"ActiveHomeDrive=C:");Has(snapshot,"KnownHomeCount=1");Has(snapshot,"Language=pt-br");
            Has(snapshot,"Observed5hUsedPct=22.5");Has(snapshot,"ObservedWeeklyUsedPct=unknown");Has(snapshot,"retry=1760000123");Has(snapshot,"NotInSample");Has(snapshot,"T1 state=ReadyAfterLimit");Has(snapshot,"ObservationReason=unknown");Has(snapshot,"DispatchQuotaGate=MissingOrStale");Has(snapshot,"PrimaryResetEpoch=unknown");
            DiagnosticExport.WriteReport(output,snapshot);string report=File.ReadAllText(output), log=File.ReadAllText(journal);
            foreach(string s in new[]{report,log}){Not(s,secret);Not(s,"9876543");Not(s,"T9999");Not(s,"MALFORMED");Has(s,"gate=AutoDisabled");Has(s,"target=T1");Has(s,"reason=D01");Has(s,"outcome=ReceiptUnconfirmed");
                Check(Occurs(s,"gate=EvaluateTargets")==1,"gate dedup");}
            Has(report,"Poll=0 Eligible=8 Done=98");Not(report,"Done=0");Not(report,"Poll=8 Done=12");
            Check(Throws(delegate{DiagnosticExport.WriteReport(output,snapshot);}),"no overwrite");Check(File.ReadAllText(output)==report,"preserved confirmed file");
            Check(Throws(delegate{DiagnosticExport.WriteReport(Path.Combine(dir,"untrusted.txt"),secret);}),"no arbitrary report text");
            Check(Throws(delegate{DiagnosticExport.WriteReport(Path.Combine(dir,"unsupported.zip"),snapshot);}),"txt only");
            foreach(string language in new[]{"de","fr","xx"}){cfg.Language=language;string q=DiagnosticExport.Snapshot(cfg,null,@"\\not-local\private");Has(q,"Language="+(language=="xx"?"unknown":language));Has(q,"CLI_drive=nonlocal");Has(q,"Observation=unavailable");}
            for(int i=0;i<220;i++)DiagnosticExport.Note("DISPATCH_RESULT","target=T1 outcome=Confirmed elapsedMs="+i.ToString(CultureInfo.InvariantCulture));
            DiagnosticExport.FlushTestEvents();var recent=File.ReadAllLines(journal);
            Check(recent.Length<=192,"journal event cap");Check(new FileInfo(journal).Length<=65536,"journal bytes cap");Has(recent[recent.Length-1],"elapsedMs=219");
            for(int i=0;i<200;i++)DiagnosticExport.TargetTag("synthetic-ID-"+i);
            Check(DiagnosticExport.TargetTag("beyond-table")=="Unknown","bounded aliases");
            DiagnosticExport.WriteReport(output2,snapshot);Not(File.ReadAllText(output2),secret);
            Console.WriteLine("PASS: "+assertions+" diagnostic privacy/functional assertions. 10,000 repeated gate calls: "+watch.ElapsedMilliseconds+" ms; one gate transition recorded.");
            return 0;
        }
    }
}
