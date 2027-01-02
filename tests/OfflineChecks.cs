using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace CodexTray
{
    // Tests have their own entry point; they never start CodexTray, submit to a chat,
    // start a monitor, read a real rollout, purchase anything, or save to the user's profile.
    internal static class OfflineChecks
    {
        static int checks;
        static readonly string A = "11111111-1111-1111-1111-111111111111";
        static readonly string B = "22222222-2222-2222-2222-222222222222";
        static readonly string C = "33333333-3333-3333-3333-333333333333";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        static void Check(bool value,string label) { if(!value) throw new Exception(label); ++checks; }
        static void Same(string got,string want,string label) { Check(string.Equals(got,want,StringComparison.Ordinal),label+" (got '"+got+"', expected '"+want+"')"); }
        static AppConfig Config() { var c=new AppConfig{MemoryOnly=true}; c.SelectedThreadIds=new List<string>{A,B}; return c; }
        static void Messages(string dir)
        {
            Loc.SetLanguage("en");
            var cfg=Config();
            Check(!cfg.AllowCredits,"New configs cannot opt in to paid credits implicitly");
            Check(!cfg.OnlyOnLimit,"Fresh setup defaults to continuous mode only for explicitly selected chats");
            Check(cfg.BufferSec==10,"Fresh reset buffer is ten seconds");
            long tick=CodexMonitor.NowEpoch();
            Check(DaemonPackage.IsSafeArchiveEntry("bin/codex.exe")&&DaemonPackage.IsSafeArchiveEntry("codex-package.json"),"Official package entry names allowed");
            foreach(string path in new[]{"../bin/codex.exe","bin/../codex.exe","/bin/codex.exe","bin/C:bad","bin//bad","bin/bad.","elsewhere/file"})
                Check(!DaemonPackage.IsSafeArchiveEntry(path),"Unsafe archive entry rejected: "+path);
            var setupSnap=new CodexSnapshot{QuotaObservedEpoch=tick};
            Check(!DispatchTiming.SetupQuotaNeedsRefresh(setupSnap,tick+15),"Fresh setup quota reused for nonbillable preparation");
            Check(DispatchTiming.SetupQuotaNeedsRefresh(setupSnap,tick+16)&&DispatchTiming.SetupQuotaNeedsRefresh(setupSnap,tick-1)&&DispatchTiming.SetupQuotaNeedsRefresh(null,tick),"Stale, future or missing setup quota refreshed");
            var token=new CodexMonitor.DaemonReadyToken{Exe=@"C:\App\codex.exe",Home=@"E:\Codex",CheckedAt=tick};
            Check(CodexMonitor.IsDaemonReadyToken(token,token.Exe,token.Home,tick+2),"Fresh readiness token scoped to exact executable and home");
            Check(!CodexMonitor.IsDaemonReadyToken(token,token.Exe,@"C:\Other",tick+2)&&!CodexMonitor.IsDaemonReadyToken(token,token.Exe,token.Home,tick+21),"Daemon token cannot authorize another home or stale readiness");
            Check(!cfg.ShowUsedQuota,"Widget defaults to remaining quota display");
            Check(!cfg.UsePerChatMessages,"Shared is default");
            cfg.SetCommonMessage("common"); cfg.SetThreadMessage(B,"B only");
            Same(cfg.GetMessageForThread(A),"common","First chat receives shared");
            Same(cfg.GetMessageForThread(B),"common","Hidden per-chat draft not dispatched in shared mode");
            cfg.MarkMessageConfirmed(A,"not the submitted text",false);
            Same(cfg.GetMessageForThread(A),"common","Unrelated receipt must not reset");
            cfg.MarkMessageConfirmed(A,"common",false);
            Same(cfg.GetMessageForThread(A),"continue","Confirmed chat falls back to localized default");
            Same(cfg.GetMessageForThread(B),"common","Sibling not reset");
            Same(cfg.GetCommonMessage(),"common","Common text remains pending for unconfirmed selection");
            cfg.UsePerChatMessages=true;
            Same(cfg.GetMessageForThread(A),"continue","No inherited shared message in individual mode");
            Same(cfg.GetMessageForThread(B),"B only","Individual mode uses its saved draft");
            cfg.SentHistory[B]=new SentRecord{PendingText="common",PendingPerChat=false,PendingOffset=29};
            cfg.AllowCredits=true;
            var cp=Path.Combine(dir,"config.json");
            cfg.ShowUsedQuota=true;
            Check(cfg.SaveTo(cp),"State written to temporary profile"); cfg=AppConfig.LoadFrom(cp);
            Check(cfg.ShowUsedQuota,"Widget spent/remaining choice persists");
            Check(cfg.AllowCredits,"Explicit credit opt-in persists");
            Check(cfg.UsePerChatMessages,"Mode persists");
            Check(cfg.SentHistory[B].PendingPerChat==false && cfg.SentHistory[B].PendingText=="common" && cfg.SentHistory[B].PendingOffset==29,"Pending source and offset persist");
            Check(cfg.SelectedThreadIds.Contains(A)&&cfg.SelectedThreadIds.Contains(B),"Selection round-trips");
            Same(cfg.GetMessageForThread(A),"continue","Consumed state survives restart");
            Same(cfg.GetMessageForThread(B),"B only","Custom text survives restart");
            cfg.MarkMessageConfirmed(B,"common",false);
            Same(cfg.GetMessageForThread(B),"B only","Late shared receipt doesn't consume hidden per-chat draft");
            Same(cfg.GetCommonMessage(),"continue","All shared recipients consumed");
            cfg.SetThreadMessage(B,"replacement"); cfg.MarkMessageConfirmed(B,"B only",true);
            Same(cfg.GetMessageForThread(B),"replacement","Late receipt must not erase edited draft");
            cfg.SetCommonMessage("next");
            cfg.UsePerChatMessages=false;
            Same(cfg.GetMessageForThread(A),"next","New common edit re-arms first chat");
            Same(cfg.GetMessageForThread(B),"next","New common edit re-arms second chat");
            cfg.MarkMessageConfirmed(B,"replacement",true);
            Same(cfg.GetMessageForThread(B),"next","Late individual receipt doesn't consume shared draft");
            Check(cfg.GetThreadMessageOverride(B)==null,"Late individual receipt consumes correct source");
            cfg.MarkMessageConfirmed(B,"next",false); cfg.MarkMessageConfirmed(B,"next",false);
            Same(cfg.GetMessageForThread(A),"next","Duplicate/out-of-order receipt is harmless");
            cfg.UsePerChatMessages=true;
            cfg.SetThreadMessage(A,"private"); cfg.SetThreadMessage(A,null);
            Same(cfg.GetMessageForThread(A),"continue","Clearing per-chat override does not inherit shared text");
            cfg.UsePerChatMessages=false;
            Same(cfg.GetMessageForThread(A),"next","Switch back preserves untouched shared draft");
            cfg.MarkMessageConfirmed(A,"next",false);
            Loc.SetLanguage("ru"); Same(cfg.GetMessageForThread(B),"продолжи","RU continue");
            Loc.SetLanguage("uk"); Same(cfg.GetMessageForThread(B),"продовжуй","Ukrainian continue");
            var old=Thread.CurrentThread.CurrentUICulture;
            try {
                Thread.CurrentThread.CurrentUICulture=new CultureInfo("uk-UA");
                Loc.SetLanguage("auto"); Same(cfg.GetMessageForThread(A),"продовжуй","Automatic Ukrainian locale");
            } finally {Thread.CurrentThread.CurrentUICulture=old; Loc.SetLanguage("en");}
            var legacy=Path.Combine(dir,"migration.json");
            File.WriteAllText(legacy,"{\"Message\":\"old draft\",\"SelectedThreadIds\":[\""+A+"\",\""+B+"\"],\"AutoEnabled\":false}",Utf8);
            cfg=AppConfig.LoadFrom(legacy);
            Check(!cfg.AllowCredits&&!cfg.AutoEnabled,"Migrated config cannot enable credits or auto-send by itself");
            Same(cfg.GetMessageForThread(B),"old draft","Retain custom message from old config");
            string longMessage = "First paragraph\r\n\r\n" + new string('x', 10000) + "\r\nLast paragraph with \"quotes\" and \\path";
            cfg.SetCommonMessage(longMessage);
            Check(cfg.SaveTo(cp), "Long multiline prompt saves without truncation");
            cfg = AppConfig.LoadFrom(cp);
            Same(cfg.GetMessageForThread(A),longMessage,"Long multiline prompt round-trips exactly");
            Check(CodexMonitor.IsQueueMessageLengthValid(new ThreadInfo{Id=A,Cwd="C:\\work"},longMessage),"Long prompt fits the Windows queue invocation");
            Check(!CodexMonitor.IsQueueMessageLengthValid(new ThreadInfo{Id=A,Cwd="C:\\work"},new string('\"',20000)),"Escaping overflow is rejected before queueing");
        }
        static CodexSnapshot Snapshot(long t)
        {
            return new CodexSnapshot{HasRateLimits=true,HasPrimaryQuota=true,HasSecondaryQuota=true,
                Used5hPct=22,UsedWeeklyPct=32,Reset5hEpoch=t+15000,ResetWeeklyEpoch=t+172800,
                QuotaObservedEpoch=t-2, OrdinaryUsageAllowed=true, SpendControlReached=false, HasCredits=true, UnlimitedCredits=false, CreditBalance=12m};
        }
        static void Credits(long now)
        {
            var s=Snapshot(now);
            Check(CodexMonitor.CanDispatch(s,false,now),"Normal verified quota works without credits");
            s.Used5hPct=100; s.OrdinaryUsageAllowed=false;
            Check(!CodexMonitor.CanDispatch(s,false,now),"Paid balance cannot override opt-out");
            Check(CodexMonitor.CanDispatch(s,true,now),"Explicit opt-in allows verified paid balance");
            s.SpendControlReached=true; Check(!CodexMonitor.CanDispatch(s,true,now),"Hard spend control blocks paid dispatch"); s.SpendControlReached=false; s.HasCredits=false; s.CreditBalance=0;
            Check(!CodexMonitor.CanDispatch(s,true,now),"No available credit: do not send");
            s=Snapshot(now);s.WeeklyBlocked=true;s.UsedWeeklyPct=100;s.OrdinaryUsageAllowed=false;
            Check(!CodexMonitor.CanDispatch(s,false,now),"Weekly exhaustion blocks unpaid sends");
            Check(!CodexMonitor.CanDispatch(new CodexSnapshot(),false,now),"Unknown budget is not authorisation");
        }
        static void DispatchReservation(long now)
        {
            var cfg=Config();cfg.MemoryOnly=true;cfg.AutoEnabled=true;
            var s=Snapshot(now);
            Check(CodexTrayApp.MaySubmitReserved(cfg,A,true,s,now),"Fresh budget and current selection allow the final dispatch gate");
            cfg.SelectedThreadIds.Remove(A);
            Check(!CodexTrayApp.MaySubmitReserved(cfg,A,true,s,now),"Deselecting while transport prepares revokes send permission");
            cfg.SelectedThreadIds.Add(A);cfg.AutoEnabled=false;
            Check(!CodexTrayApp.MaySubmitReserved(cfg,A,true,s,now)&&CodexTrayApp.MaySubmitReserved(cfg,A,false,s,now),
                "Switching off auto revokes automatic but not explicit manual request");
            cfg.AutoEnabled=true;s.Used5hPct=100;s.OrdinaryUsageAllowed=false;cfg.AllowCredits=true;
            Check(CodexTrayApp.MaySubmitReserved(cfg,A,true,s,now),"Explicitly authorized credits pass final preflight");
            cfg.AllowCredits=false;
            Check(!CodexTrayApp.MaySubmitReserved(cfg,A,true,s,now),"Credit opt-out takes effect during preparation");
            SentRecord previous=new SentRecord{ResetEpoch=now-200},pending=new SentRecord{PendingText="test"},other=new SentRecord{PendingText="other"};
            cfg.SentHistory[A]=pending;
            Check(!CodexTrayApp.RestoreUnsubmittedReservation(cfg,A,other,previous)&&object.ReferenceEquals(cfg.SentHistory[A],pending),
                "Rollback cannot discard a newer reservation for this chat");
            Check(CodexTrayApp.RestoreUnsubmittedReservation(cfg,A,pending,previous)&&object.ReferenceEquals(cfg.SentHistory[A],previous),
                "Verified pre-transport refusal restores the original receipt");
            cfg.SentHistory[A]=pending;
            Check(CodexTrayApp.RestoreUnsubmittedReservation(cfg,A,pending,null)&&!cfg.SentHistory.ContainsKey(A),
                "Verified refusal without previous receipt clears never-sent reservation");
            s=Snapshot(now);cfg.UsePerChatMessages=false;cfg.SetCommonMessage("test");
            pending.PendingPerChat=false;cfg.SentHistory[A]=pending;
            Check(CodexTrayApp.MaySubmitReserved(cfg,A,true,s,now,pending),"Original reservation remains valid with same draft, mode and budget");
            cfg.SetCommonMessage("changed");
            Check(!CodexTrayApp.MaySubmitReserved(cfg,A,true,s,now,pending),"Editing pending draft revokes final queue permission");
            cfg.SetCommonMessage("test");cfg.UsePerChatMessages=true;cfg.SetThreadMessage(A,"test");
            Check(!CodexTrayApp.MaySubmitReserved(cfg,A,true,s,now,pending),"Changing source mode revokes old reservation even with identical text");
        }
        static void RunningStop(long now)
        {
            var cfg=Config();cfg.AutoEnabled=true;cfg.AllowCredits=false;
            var s=Snapshot(now);s.OrdinaryUsageAllowed=false;
            var ti=new ThreadInfo{Id=A,State=ThreadStateKind.Working,InProgress=true};
            Check(CodexMonitor.IsOrdinaryUsageBlocked(s,now)&&CodexTrayApp.ShouldCheckRunningStop(cfg,ti,s,now),
                  "Explicit fresh ordinary-quota exhaustion permits a selected active turn stop check");
            cfg.AutoEnabled=false;
            Check(!CodexTrayApp.ShouldCheckRunningStop(cfg,ti,s,now),"Master auto switch OFF cannot stop a real running turn");
            cfg.AutoEnabled=true;cfg.AllowCredits=true;
            Check(!CodexTrayApp.ShouldCheckRunningStop(cfg,ti,s,now),"Credits allowed suppresses automatic stop");
            cfg.AllowCredits=false;ti.Id=C;
            Check(!CodexTrayApp.ShouldCheckRunningStop(cfg,ti,s,now),"Unselected turn is never interrupted");
            ti.Id=A;ti.InProgress=false;
            Check(!CodexTrayApp.ShouldCheckRunningStop(cfg,ti,s,now),"Stale Working state without InProgress is not sufficient");
            ti.InProgress=true;ti.State=ThreadStateKind.Completed;
            Check(!CodexTrayApp.ShouldCheckRunningStop(cfg,ti,s,now),"Completed chat is not a running turn");
            ti.State=ThreadStateKind.Working;
            s.QuotaObservedEpoch=now-91;
            Check(!CodexMonitor.IsOrdinaryUsageBlocked(s,now)&&!CodexTrayApp.ShouldCheckRunningStop(cfg,ti,s,now),
                  "Stale quota cannot authorize interruption");
            s.QuotaObservedEpoch=now+1;
            Check(!CodexTrayApp.ShouldCheckRunningStop(cfg,ti,s,now),"Future-dated quota cannot authorize interruption");
            s=Snapshot(now);s.Used5hPct=100;s.UsedWeeklyPct=100;s.OrdinaryUsageAllowed=null;
            Check(!CodexTrayApp.ShouldCheckRunningStop(cfg,ti,s,now),"Displayed exhaustion without backend denial is not an interruption permission");
            s.OrdinaryUsageAllowed=true;
            Check(!CodexTrayApp.ShouldCheckRunningStop(cfg,ti,s,now),"Authoritative ordinary-quota access overrides stale display percentages");
            Check(!CodexTrayApp.ShouldCheckRunningStop(cfg,ti,new CodexSnapshot(),now),"Missing authoritative account snapshot never stops a task");
        }
        static void VerifiedTurnIdentity()
        {
            var d=new JavaScriptSerializer();
            Func<string,Dictionary<string,object>> parse=delegate(string json){return d.Deserialize<Dictionary<string,object>>(json);};
            string item="{\"id\":\""+B+"\",\"status\":\"inProgress\",\"completedAt\":null}";
            var turn= parse("{\"data\":["+item+"]}");
            var thread= parse("{\"thread\":{\"id\":\""+A+"\",\"source\":\"vscode\",\"ephemeral\":false,\"status\":{\"type\":\"active\"},\"parentThreadId\":null,\"agentNickname\":null,\"agentRole\":null}}");
            var body=(Dictionary<string,object>)thread["thread"];
            Func<string> check=delegate{return CodexMonitor.GetVerifiedRunningTurn(A,thread,turn);};
            Same(check(),B,"Only exact active top-level thread and active turn verified");
            body["id"]=C;Check(check()==null,"Different backend thread identity rejected");body["id"]=A;
            foreach(string source in new[]{"exec","future-unknown"})
            {body["source"]=source;Check(check()==null,"Noninteractive source "+source+" rejected");}
            body["source"]=parse("{\"subagent\":{}}");Check(check()==null,"Agent source object cannot be interrupted");
            body["source"]="cli";Same(check(),B,"Recognized CLI interactive source permitted");
            body["source"]="appServer";Same(check(),B,"Recognized desktop app-server interactive source permitted");
            body["ephemeral"]=true;Check(check()==null,"Ephemeral task rejected");
            body.Remove("ephemeral");Check(check()==null,"Missing ephemeral flag is not an authorized stop");
            body["ephemeral"]=false;
            foreach(string key in new[]{"parentThreadId","agentNickname","agentRole"})
            {body[key]=C;Check(check()==null,"Child identity metadata "+key+" rejected");body[key]=null;}
            ((Dictionary<string,object>)body["status"])["type"]="idle";Check(check()==null,"Inactive backend thread rejected");
            ((Dictionary<string,object>)body["status"])["type"]="active";
            turn=parse("{\"data\":[]}");Check(check()==null,"No active turn rejected");
            turn=parse("{\"data\":["+item+","+item+"]}");Check(check()==null,"Ambiguous active-turn list rejected");
            turn=parse("{\"data\":["+item.Replace("inProgress","completed")+"]}");Check(check()==null,"Completed turn rejected");
            turn=parse("{\"data\":["+item.Replace("null","1234")+"]}");Check(check()==null,"Turn with completion stamp rejected");
            turn=parse("{\"data\":["+item.Replace(B,"not-a-guid")+"]}");Check(check()==null,"Invalid turn identifier rejected");
            Check(CodexMonitor.GetVerifiedRunningTurn(A,null,turn)==null&&CodexMonitor.GetVerifiedRunningTurn(A,thread,null)==null,
                  "Missing thread or turn response never guesses stop target");
        }
        static void DraftRouteIdentity()
        {
            Check(DraftTransport.HasClassToken("ProseMirror ProseMirror-focused","ProseMirror"),"Focused composer keeps exact class token identity");
            Check(!DraftTransport.HasClassToken("NotProseMirror ProseMirror-focused","ProseMirror"),"Class suffix or substring cannot identify composer");
            Check(DraftTransport.IsCurrentPage("current=page;expanded=false"),"Native UIA confirms the active sidebar row");
            Check(!DraftTransport.IsCurrentPage("current=false;label=current=page"),"Non-current rows and incidental labels cannot confirm target");
            Check(DraftTransport.IsThreadPaneClass("thread-scroll-container flex"),"Codex Work composer container is recognized");
            Check(DraftTransport.IsThreadPaneClass("thread-pane enabled-abc"),"Docked Codex composer container is recognized");
            Check(!DraftTransport.IsThreadPaneClass("not-thread-pane thread-scroll-container-placeholder"),"Similar container names cannot identify thread pane");
            string alias="client-new-thread:"+C;
            Func<string,string> route=delegate(string path){return new JavaScriptSerializer().Serialize(new Dictionary<string,object>{{"route",path}});};
            Check(DraftTransport.RouteMatches(route("/local/"+A),A,null),"Draft composer route exact requested local chat");
            Check(DraftTransport.RouteMatches(route("/local/local%3A"+A),A,null),"Canonical encoded local alias of same chat");
            Check(DraftTransport.RouteMatches(route("/local/"+Uri.EscapeDataString(alias)),A,alias),"Verified explicit client alias accepted");
            Check(!DraftTransport.RouteMatches(route("/local/"+Uri.EscapeDataString(alias)),A,null),"Unverified client alias cannot select composer");
            Check(!DraftTransport.RouteMatches(route("/local/"+B),A,null),"Different valid UUID route rejected");
            Check(!DraftTransport.RouteMatches(route("/cloud/"+A),A,null),"Wrong route type prohibited");
            Check(!DraftTransport.RouteMatches(route("/local/"+A+"?x=1"),A,null),"Query-bearing route cannot verify composer");
            Check(!DraftTransport.RouteMatches(route("/local/"+A+"#fragment"),A,null),"Fragment-bearing route cannot verify composer");
            Check(!DraftTransport.RouteMatches(route("/local/"+A+"%2fother"),A,null),"Encoded nested route cannot verify composer");
            Check(!DraftTransport.RouteMatches(route("/local/"+A+"%5Cother"),A,null),"Encoded path separator rejected");
            Check(!DraftTransport.RouteMatches("malformed",A,alias),"Malformed route is unknown not empty");
            Check(!DraftTransport.RouteMatches(route("/local/unknown"),"unknown",null),"Non-GUID thread cannot be resolved");
        }
        static void ComposerReadiness()
        {
            Check(DraftTransport.PrimaryAction("Начать голосовой чат") == ComposerAction.VoicePlaceholder,"Actual Russian voice CTA is not Send");
            Check(DraftTransport.IsPackagedCodexPath(@"C:\Program Files\WindowsApps\OpenAI.Codex_1.2.3_x64__xyz\app\ChatGPT.exe") &&
                  DraftTransport.IsPackagedCodexPath(@"C:\Program Files\WindowsApps\OpenAI.Codex_1.2.3_x64__xyz\app\Codex.exe"),"Desktop identity independent of window title");
            Check(!DraftTransport.IsPackagedCodexPath(@"C:\Other\ChatGPT.exe") && !DraftTransport.IsPackagedCodexPath(@"C:\Program Files\WindowsApps\Other_1\ChatGPT.exe"),"Spoof window executable rejected");
            Check(DraftTransport.IsCodexPackageFamily("OpenAI.Codex_2p2nqsd0c76g0")&&!DraftTransport.IsCodexPackageFamily("OpenAI.Codex_fake")&&!DraftTransport.IsCodexPackageFamily(null),"Actual package family must match, not only file path");
            Check(DraftTransport.IsOnlyKnownDatabase(@"E:\Codex\state.sqlite",new[]{@"E:\Codex\state.sqlite",@"e:\codex\state.sqlite"}),"One physical desktop database is enough on relocated drive");
            Check(!DraftTransport.IsOnlyKnownDatabase(@"E:\Codex\state.sqlite",new[]{@"E:\Codex\state.sqlite",@"C:\User\state.sqlite"}) &&
                  !DraftTransport.IsOnlyKnownDatabase(@"E:\Codex\state.sqlite",new[]{@"E:\Codex\state.sqlite",null}),"Multiple or unreadable desktop state databases require explicit route transition");
            Check(DraftTransport.IsThreadUnderHome(@"D:\CodexHome\sessions\2026\rollout.jsonl",@"D:\CodexHome") &&
                  !DraftTransport.IsThreadUnderHome(@"D:\CodexHomeOther\sessions\rollout.jsonl",@"D:\CodexHome") &&
                  !DraftTransport.IsThreadUnderHome(@"D:\CodexHome\config.json",@"D:\CodexHome") &&
                  !DraftTransport.IsThreadUnderHome(@"D:\CodexHome\sessions\nested\sessions\fake.jsonl",@"D:\CodexHome"),"Session path must match exact nearest home");
            Check(DraftTransport.PrimaryAction("Start voice chat") == ComposerAction.VoicePlaceholder,"Exact English voice CTA is not Send");
            Check(DraftTransport.PrimaryAction("Start a voice chat") == ComposerAction.VoicePlaceholder,"Exact alternate English voice CTA is not Send");
            Check(DraftTransport.PrimaryAction("Отправить") == ComposerAction.Send && DraftTransport.PrimaryAction("Send") == ComposerAction.Send && DraftTransport.PrimaryAction("Надіслати") == ComposerAction.Send,"Existing localized Send allowlist remains");
            Check(DraftTransport.PrimaryAction("Start voice chat now") == ComposerAction.Unknown && DraftTransport.PrimaryAction("Send later") == ComposerAction.Unknown && DraftTransport.PrimaryAction("") == ComposerAction.Unknown,"Unknown or substring action never classified");
            Check(DraftTransport.IsKnownEmptyLabel("Работайте с Codex") && DraftTransport.IsKnownEmptyLabel("Work with Codex"),"Known exact UI placeholder labels");
            foreach(string label in new[]{"Працюйте разом із Codex","Працюйте разом з Codex","Trabaja con Codex","Trabalhe com o Codex","Mit Codex arbeiten","Travailler avec Codex"}) Check(DraftTransport.IsKnownEmptyLabel(label),"Exact localized placeholder "+label);
            foreach(string name in new[]{"Почати голосовий чат","Розпочати голосовий чат","Iniciar chat de voz","Iniciar conversa por voz","Sprachchat starten","Démarrer un chat vocal"}) Check(DraftTransport.PrimaryAction(name)==ComposerAction.VoicePlaceholder,"Localized voice is never a Send action "+name);
            Check(!DraftTransport.IsKnownEmptyLabel("Работайте с Codex теперь") && !DraftTransport.IsKnownEmptyLabel("Work with Codex!"),"Placeholder prefixes or arbitrary text never blank");
            Check(DraftTransport.IsEmptyStructure(1,true,"ProseMirror-trailingBreak",true),"Exact single trailing break structural proof");
            Check(!DraftTransport.IsEmptyStructure(2,true,"ProseMirror-trailingBreak",true) && !DraftTransport.IsEmptyStructure(1,true,"ProseMirror-trailingBreak-preview",true) && !DraftTransport.IsEmptyStructure(1,false,"ProseMirror-trailingBreak",true) && !DraftTransport.IsEmptyStructure(1,true,"ProseMirror-trailingBreak",false),"Missing/extra/nontext/foreign child cannot prove blank");
            const string splitFrame = "Frame-HWLnAH text-size-chat overflow-y-auto RichTextInput-j_tVa5 composer-NYb0tQ vertical-scroll-fade-mask scrollbar-on-hover";
            Check(DraftTransport.IsSplitComposerScope(splitFrame,"contents","thread-scroll-container"),"Current split composer frame exact bounded scope");
            Check(DraftTransport.IsSplitComposerScope(splitFrame.Replace("j_tVa5","newhash").Replace("NYb0tQ","newhash"),"contents","thread-pane"),"CSS hash changes cannot break known scope tokens");
            Check(!DraftTransport.IsSplitComposerScope(splitFrame,"contents unrelated","thread-scroll-container"),"Unrecognized scope class fails closed");
            Check(!DraftTransport.IsSplitComposerScope(splitFrame,"contents","transcript"),"Split frame cannot search unrelated pane");
            Check(!DraftTransport.IsSplitComposerScope(splitFrame.Replace("composer-NYb0tQ","composer-"),"contents","thread-scroll-container"),"Empty class suffix never qualifies");
            Check(!DraftTransport.IsSplitComposerScope(splitFrame.Replace("RichTextInput-j_tVa5","notRichTextInput-j_tVa5"),"contents","thread-scroll-container"),"Partial token never qualifies");
            Check(!DraftTransport.IsSplitComposerScope(splitFrame.Replace("vertical-scroll-fade-mask","unknown"),"contents","thread-scroll-container"),"Missing structural marker fails closed");
            Check(!DraftTransport.IsSplitComposerScope(null,"contents","thread-scroll-container"),"Null frame fails closed");
            const string directGlyph="icon-xs inline-flex items-center justify-center align-middle text-codex-description";
            const string nestedGlyph="icon-leading text-default";
            Check(DraftTransport.IsKnownToolbarGlyph(directGlyph,true,false,true) && DraftTransport.IsKnownToolbarGlyph(nestedGlyph,false,true,true),"Only proven small composer toolbar glyphs are excluded from attachment guard");
            Check(!DraftTransport.IsKnownToolbarGlyph(directGlyph,false,false,true) && !DraftTransport.IsKnownToolbarGlyph(nestedGlyph,true,false,true) && !DraftTransport.IsKnownToolbarGlyph(nestedGlyph,false,true,false) && !DraftTransport.IsKnownToolbarGlyph("attachment-preview icon-leading text-default",false,true,true),"Foreign, oversized, unknown attachment images remain blockers");
            bool waiting;
            Check(DraftTransport.ClassifyComposer(ComposerAction.VoicePlaceholder,1,true,true,true,false,false,true,true,false,false,out waiting)==DraftState.Empty&&!waiting,"Verified blank Value+structure recognizes empty voice CTA despite contaminated TextPattern");
            Check(DraftTransport.ClassifyComposer(ComposerAction.VoicePlaceholder,1,true,true,true,false,false,false,true,false,false,out waiting)==DraftState.Unknown&&waiting,"Voice CTA with nonblank/unknown value waits; not fallback send");
            Check(DraftTransport.ClassifyComposer(ComposerAction.VoicePlaceholder,1,true,true,true,false,true,true,false,false,false,out waiting)==DraftState.Unknown&&waiting,"Voice needs exact structural proof even if text looks blank");
            Check(DraftTransport.ClassifyComposer(ComposerAction.VoicePlaceholder,1,true,true,true,true,false,true,true,false,false,out waiting)==DraftState.Unknown&&waiting,"Retained draft survives voice CTA");
            Check(DraftTransport.ClassifyComposer(ComposerAction.VoicePlaceholder,1,true,true,true,false,false,true,true,true,false,out waiting)==DraftState.Unknown&&waiting,"Unknown attachment/preview must prevent configured fallback");
            Check(DraftTransport.ClassifyComposer(ComposerAction.VoicePlaceholder,1,true,true,true,false,false,true,true,false,true,out waiting)==DraftState.Unknown&&waiting,"Voice with upload progress waits");
            Check(DraftTransport.ClassifyComposer(ComposerAction.VoicePlaceholder,1,true,false,true,false,false,true,true,false,false,out waiting)==DraftState.Unknown&&waiting,"Disabled voice CTA cannot confirm readiness");
            Check(DraftTransport.ClassifyComposer(ComposerAction.VoicePlaceholder,2,true,true,true,false,false,true,true,false,false,out waiting)==DraftState.Unknown&&!waiting,"Multiple primary/voice controls fail closed");
            Check(DraftTransport.ClassifyComposer(ComposerAction.VoicePlaceholder,1,false,true,true,false,false,true,true,false,false,out waiting)==DraftState.Unknown&&!waiting,"Voice from different composer group is rejected");
            Check(DraftTransport.ClassifyComposer(ComposerAction.Send,1,true,true,true,true,false,false,false,true,false,out waiting)==DraftState.Occupied&&!waiting,"Enabled native Send submits existing attachment/draft as-is");
            Check(DraftTransport.ClassifyComposer(ComposerAction.Send,1,true,true,true,true,false,false,false,true,true,out waiting)==DraftState.Unknown&&waiting,"Enabled Send with upload progress remains pending");
            Check(DraftTransport.ClassifyComposer(ComposerAction.Send,1,true,false,true,true,false,false,false,false,false,out waiting)==DraftState.Unknown&&waiting,"Disabled Send with retained draft remains pending");
            Check(DraftTransport.ClassifyComposer(ComposerAction.Send,1,true,false,true,false,false,false,false,false,false,out waiting)==DraftState.Unknown&&waiting,"Disabled Send with nonblank or unverifiable value is not Empty");
            Check(DraftTransport.ClassifyComposer(ComposerAction.Send,1,true,false,true,false,true,false,false,false,false,out waiting)==DraftState.Empty&&!waiting,"Old disabled Send with bounded blank proof still uses configured fallback");
            Check(DraftTransport.ClassifyComposer(ComposerAction.Send,1,true,false,true,false,false,true,true,false,false,out waiting)==DraftState.Empty&&!waiting,"Disabled native Send + exact blank value and structure recognizes empty");
            Check(DraftTransport.ClassifyComposer(ComposerAction.Send,1,true,true,false,false,false,false,false,false,false,out waiting)==DraftState.Unknown&&!waiting,"Real Send without InvokePattern cannot dispatch");
            Check(DraftTransport.ClassifyComposer(ComposerAction.Unknown,1,true,true,true,false,true,true,true,false,false,out waiting)==DraftState.Empty&&!waiting,"Unknown localized primary with strict blank structure uses queue only");
            Check(DraftTransport.ClassifyComposer(ComposerAction.Unknown,1,true,true,true,true,true,true,true,false,false,out waiting)==DraftState.Unknown,"Unknown action cannot invoke existing draft");
            Check(DraftTransport.ClassifyComposer(ComposerAction.Unknown,1,true,true,true,false,true,true,true,true,false,out waiting)==DraftState.Unknown,"Unknown action cannot override attachment");
            Check(DraftTransport.ClassifyComposer(ComposerAction.Unknown,1,true,true,true,false,true,false,true,false,false,out waiting)==DraftState.Unknown,"Unknown action requires exact verified value");
            Check(DraftTransport.ClassifyComposer(ComposerAction.Unknown,1,true,true,true,false,true,true,false,false,false,out waiting)==DraftState.Unknown,"Unknown action requires exact structure");
            Check(DraftTransport.ClassifyComposer(ComposerAction.Unknown,1,true,false,true,false,true,true,true,false,false,out waiting)==DraftState.Unknown,"Disabled unknown primary never queues");
            foreach(string stop in new[]{"Stop","Зупинити","Остановить","Detener","Parar","Stopp","Arrêter"}) Check(DraftTransport.PrimaryAction(stop)==ComposerAction.Busy,"Known active stop control is never send or empty");
            Check(DraftTransport.ClassifyComposer(ComposerAction.Busy,1,true,true,true,false,true,true,true,false,false,out waiting)==DraftState.Unknown&&waiting,"Busy primary never queues");
            foreach(string remove in new[]{"Видалити файл","Entfernen Bild","Supprimer fichier","Remove image","Eliminar archivo","Remover foto"}) Check(DraftTransport.IsPossibleAttachmentControl(remove,"",true),"Localized attachment remover "+remove);
            Check(DraftTransport.IsPossibleAttachmentControl("","file-chip text",false)&&!DraftTransport.IsPossibleAttachmentControl("Add attachment","composer-toolbar",true),"Structural attachment guard does not mistake add toolbar for attachment");
        }
        static void DraftReservationStorage(string dir,long now)
        {
            string path=Path.Combine(dir,"draft-reservation-fixture.json");var cfg=Config();
            cfg.SetCommonMessage("configured fallback");
            cfg.SetThreadMessage(A,"individual fallback");
            cfg.SentHistory[A]=new SentRecord{PendingExistingDraft=true,PendingOffset=73,ResetEpoch=now};
            Check(cfg.SentHistory[A].HasPending&&cfg.SentHistory[A].PendingText==null,"Existing user composer draft uses content-free receipt reservation");
            Check(cfg.SaveTo(path),"Existing draft receipt saved only to isolated synthetic profile");
            cfg=AppConfig.LoadFrom(path);
            cfg.MemoryOnly=true;cfg.AutoEnabled=true;
            Check(cfg.SentHistory[A].PendingExistingDraft&&cfg.SentHistory[A].HasPending&&cfg.SentHistory[A].PendingText==null&&cfg.SentHistory[A].PendingOffset==73,
                  "Restart preserves pending composer receipt without storing private draft text");
            Same(cfg.GetCommonMessage(),"configured fallback","Pending existing draft never consumes configured shared fallback");
            Same(cfg.GetThreadMessageOverride(A),"individual fallback","Pending existing draft never consumes configured individual fallback");
            var pending=cfg.SentHistory[A];
            Check(CodexTrayApp.AlreadyAttempted(pending,now+18000),"Pending composer receipt blocks automatic retries even in a later reset window");
            Check(CodexTrayApp.MaySubmitReserved(cfg,A,true,Snapshot(now),now,pending),"Verified existing draft reservation is valid with fresh quota");
            cfg.UsePerChatMessages=true;cfg.SetThreadMessage(A,"revised configured text");
            Check(CodexTrayApp.MaySubmitReserved(cfg,A,true,Snapshot(now),now,pending),"Unrelated configured prompt changes do not replace already verified composer");
            cfg.SelectedThreadIds.Remove(A);
            Check(!CodexTrayApp.MaySubmitReserved(cfg,A,true,Snapshot(now),now,pending),"Existing draft never overrides selected-chat requirement");
            cfg.SelectedThreadIds.Add(A);var spent=Snapshot(now);spent.OrdinaryUsageAllowed=false;
            Check(!CodexTrayApp.MaySubmitReserved(cfg,A,true,spent,now,pending),"Existing draft never overrides budget gate");
        }
        static void NativeDraftReceipt(string dir)
        {
            string path=Path.Combine(dir,"draft-rollout-fixture.jsonl");
            string old="{\"type\":\"event_msg\",\"payload\":{\"type\":\"user_message\",\"message\":\"old\"}}\n";
            File.WriteAllText(path,old,Utf8);long offset=new FileInfo(path).Length;
            var ti=new ThreadInfo{Id=A,FilePath=path};
            var rec=new SentRecord{PendingExistingDraft=true,PendingOffset=offset};
            Check(!CodexTrayApp.HasReceipt(ti,rec),"Old user-message event before receipt offset cannot confirm current native draft");
            File.AppendAllText(path,"{\"type\":\"response_item\",\"payload\":{\"type\":\"user_message\"}}\n",Utf8);
            Check(!CodexTrayApp.HasReceipt(ti,rec),"Nested/other event mentioning user_message doesn't confirm native composer");
            File.AppendAllText(path,"{\"type\":\"event_msg\",\"payload\":{\"type\":\"user_message\",\"images\":[\"synthetic-fixture\"]}}\n",Utf8);
            Check(CodexTrayApp.HasReceipt(ti,rec),"New native user event confirms attachment-only draft without reading its contents");
            Check(!CodexTrayApp.HasReceipt(ti,new SentRecord{PendingText="configured fallback",PendingOffset=offset}),
                  "Existing composer event cannot falsely confirm configured fallback draft");
            Check(!DraftTransport.HasNewDraftReceipt(ti,new FileInfo(path).Length+1),"Out-of-bounds offset not a native receipt");
            long modernOffset=new FileInfo(path).Length;
            var modern=new SentRecord{PendingExistingDraft=true,PendingOffset=modernOffset};
            File.AppendAllText(path,"{\"type\":\"response_item\",\"payload\":{\"type\":\"message\",\"role\":\"assistant\",\"content\":[{\"type\":\"output_text\",\"text\":\"synthetic\"}]}}\n",Utf8);
            Check(!CodexTrayApp.HasReceipt(ti,modern),"Assistant response item never confirms native user draft");
            File.AppendAllText(path,"{\"type\":\"response_item\",\"payload\":{\"type\":\"message\",\"role\":\"user\",\"content\":[{\"type\":\"input_text\",\"text\":\"configured fallback\"}]}}\n",Utf8);
            Check(CodexTrayApp.HasReceipt(ti,modern),"Modern Codex response_item user message confirms native composer");
            Check(CodexMonitor.HasNewUserMessage(ti,modernOffset,"configured fallback"),"Modern user message confirms exact configured text");
            Check(!CodexMonitor.HasNewUserMessage(ti,modernOffset,"wrong"),"Modern message prevents unrelated fallback confirmation");
        }
        static void BudgetStopResume(string dir,long now)
        {
            var cfg=Config();cfg.AutoEnabled=true;cfg.OnlyOnLimit=true;cfg.AllowCredits=false;cfg.BufferSec=30;
            var s=Snapshot(now);
            var ti=new ThreadInfo{Id=A,State=ThreadStateKind.Aborted,LastStartedTs="fixture-start",LastUserMsgTs="fixture-user"};
            Check(!CodexTrayApp.IsAutoRecipient(cfg,ti,s),"Ordinarily aborted task isn't automatically queued in limit-only mode");
            cfg.BudgetStops[A]=new BudgetStopRecord{TurnId=B,StartedTs=ti.LastStartedTs,UserTs=ti.LastUserMsgTs,ResetEpoch=now-120};
            Check(CodexTrayApp.GetMatchingBudgetStop(cfg,ti)!=null&&CodexTrayApp.IsAutoRecipient(cfg,ti,s)&&
                  CodexTrayApp.DueWindow(cfg,ti,s,now,null)==now-120,"Verified credit-stop resumes exact aborted turn after reset and fresh included quota");
            string path=Path.Combine(dir,"budget-stop-fixture.json");Check(cfg.SaveTo(path),"Verified stop saved to synthetic profile");
            cfg=AppConfig.LoadFrom(path);
            Check(CodexTrayApp.GetMatchingBudgetStop(cfg,ti)!=null,"Exact budget-stop identity persists across restart");
            cfg.BudgetStops[A].ResetEpoch=now-15;Check(!CodexTrayApp.DueWindow(cfg,ti,s,now,null).HasValue,"Acknowledged stop waits reset buffer");
            cfg.BudgetStops[A].ResetEpoch=now-120;
            s.OrdinaryUsageAllowed=false;cfg.AllowCredits=true;
            Check(!CodexTrayApp.DueWindow(cfg,ti,s,now,null).HasValue,"A stopped task never resumes on paid credits instead of included reset");
            s=Snapshot(now);cfg.AllowCredits=false;ti.State=ThreadStateKind.Completed;
            Check(!CodexTrayApp.DueWindow(cfg,ti,s,now,null).HasValue,"Completion after stop request is not an interrupted turn");
            ti.State=ThreadStateKind.Aborted;ti.LastUserMsgTs="unrelated-later-prompt";
            Check(CodexTrayApp.GetMatchingBudgetStop(cfg,ti)==null&&!CodexTrayApp.DueWindow(cfg,ti,s,now,null).HasValue,
                "Unrelated later user prompt never inherits budget-stop resume permission");
        }
        static void EarlyReset(long now)
        {
            long original=now+900,newWindow=now+18000;
            Check(CodexMonitor.IsLiveReset(original,100,newWindow,2,now),"Fresh backend rollover may occur before previously advertised clock");
            var before=new CodexSnapshot{ActiveCodexHome=@"E:\Codex",QuotaObservedEpoch=now-20,OrdinaryUsageAllowed=false,LivePrimaryUsed=100,LivePrimaryReset=original,LiveSecondaryUsed=16,LiveSecondaryReset=now+86400};
            var failure=new CodexSnapshot{ActiveCodexHome=before.ActiveCodexHome};
            var baseline=CodexMonitor.KeepResetBaseline(null,before,now);
            Check(baseline==before,"Remember complete live E drive observation for reset evidence");
            Check(CodexMonitor.KeepResetBaseline(baseline,failure,now)==before,"Transient failed stdio read preserves prior reset evidence");
            Check(!CodexMonitor.CanDispatch(failure,false,now),"Prior reset baseline cannot supply current dispatch permission");
            var after=Snapshot(now);after.ActiveCodexHome=before.ActiveCodexHome;after.LivePrimaryUsed=2;after.LivePrimaryReset=newWindow;after.LiveSecondaryUsed=16;after.LiveSecondaryReset=before.LiveSecondaryReset;
            Check(CodexMonitor.IsLiveReset(baseline.LivePrimaryReset,baseline.LivePrimaryUsed,after.LivePrimaryReset,after.LivePrimaryUsed,now),"Rollover still detectable after failed read");
            Check(CodexMonitor.KeepResetBaseline(baseline,after,now)==after,"Fresh complete sample replaces prior baseline");
            Check(CodexMonitor.KeepResetBaseline(baseline,failure,now+101)==null,"Expired baseline cannot prove later rollover");
            failure.ActiveCodexHome=@"C:\Codex";
            Check(CodexMonitor.KeepResetBaseline(baseline,failure,now)==null,"Profile change discards reset baseline");

            Check(!CodexMonitor.IsLiveReset(original,100,original,2,now),"Usage counter drop alone is not window rollover");
            Check(!CodexMonitor.IsLiveReset(original,80,newWindow,80,now),"New clock alone without usage reset is insufficient");
            Check(!CodexMonitor.IsLiveReset(original,80,newWindow,null,now),"Missing live usage cannot establish reset");
            var cfg=Config();cfg.AutoEnabled=true;cfg.OnlyOnLimit=true;cfg.BufferSec=30;cfg.AllowCredits=false;
            var ti=new ThreadInfo{Id=A,State=ThreadStateKind.Limit5h,HitLimit=true,RetryEpoch=original};
            var s=Snapshot(now);
            Check(!CodexTrayApp.DueWindow(cfg,ti,s,now,null).HasValue,"Announced future retry still waits without observed live reset");
            Check(!CodexTrayApp.DueWindow(cfg,ti,s,now,original,now-29).HasValue,"Early live reset waits configured buffer from actual observation");
            Check(CodexTrayApp.DueWindow(cfg,ti,s,now,original,now-30)==original,"Once buffer passes, retain old window identity to deduplicate early reset");
            Check(CodexTrayApp.AlreadyAttempted(new SentRecord{ResetEpoch=original},original),"Early reset identity cannot schedule same chat twice");
            Check(CodexTrayApp.AlreadyAttempted(new SentRecord{ResetEpoch=original+100},original),"Slight reset clock drift still cannot replay confirmed dispatch");
            s.OrdinaryUsageAllowed=false;
            Check(!CodexTrayApp.DueWindow(cfg,ti,s,now,original,now-31).HasValue,"New backend denial blocks even when early clock buffer elapsed");
        }
        static void ParseCreditData(long now)
        {
            var s=Snapshot(now); var d=new JavaScriptSerializer();
            string bucket="{\"limitId\":\"codex\",\"spendControlReached\":false,\"credits\":{\"hasCredits\":true,\"unlimited\":false,\"balance\":\"3.50\"}}";
            string prefix="{\"ordinaryUsageAllowed\":false,\"rateLimits\":";
            Func<string,Dictionary<string,object>> parse=delegate(string json){return d.Deserialize<Dictionary<string,object>>(json);};
            Check(CodexMonitor.ApplySpendResponse(s,parse(prefix+bucket+"}"),now),"Accept explicit backend billing response");
            Check(!CodexMonitor.CanDispatch(s,false,now)&&CodexMonitor.CanDispatch(s,true,now),"Fresh parsed paid balance honours user choice");
            Check(!CodexMonitor.CanDispatch(s,true,now+91),"Stale permission cannot spend");
            Check(!CodexMonitor.CanDispatch(s,true,now-1),"Future-dated permission cannot spend");
            var malformed=parse("{\"rateLimits\":"+bucket+"}");
            Check(!CodexMonitor.ApplySpendResponse(s,malformed,now),"Missing permission rejected");
            Check(!CodexMonitor.CanDispatch(s,false,now)&&!CodexMonitor.CanDispatch(s,true,now),"Malformed data clears old permission");
            var reached=bucket.Replace("\"spendControlReached\":false","\"spendControlReached\":true");
            var byId=parse(prefix+bucket+",\"rateLimitsByLimitId\":{\"codex\":"+reached+"}}");
            CodexMonitor.ApplySpendResponse(s,byId,now);
            Check(!CodexMonitor.CanDispatch(s,true,now),"Ordinary codex bucket takes precedence over a permissive aggregate");
            var cap=bucket.Insert(bucket.Length-1,",\"individualLimit\":{\"limit\":\"5\",\"used\":\"5\"}");
            CodexMonitor.ApplySpendResponse(s,parse(prefix+cap+"}"),now);
            Check(!CodexMonitor.CanDispatch(s,true,now),"Exhausted individual cap is respected");
            var noBalance=bucket.Replace("3.50","invalid");
            CodexMonitor.ApplySpendResponse(s,parse(prefix+noBalance+"}"),now);
            Check(!CodexMonitor.CanDispatch(s,true,now),"Unparseable balance does not authorize spending");
            Guid id=Guid.Parse(A);
            var missing=parse("{\"error\":{\"code\":-32600,\"message\":\"thread not found: "+id+"\"}}");
            Check(CodexMonitor.IsMissingTargetQuotaThread(missing,id),"Exact unloaded-thread quota error permits metadata verification");
            Check(!CodexMonitor.IsMissingTargetQuotaThread(missing,Guid.Parse(B)),"Other thread's error cannot permit fallback");
            Check(!CodexMonitor.IsMissingTargetQuotaThread(parse("{\"error\":{\"code\":-32600,\"message\":\"permission denied\"}}"),id),"Quota denial never permits fallback");
            string thread="{\"thread\":{\"id\":\""+id+"\",\"source\":\"vscode\",\"ephemeral\":false,\"modelProvider\":\"openai\"}}";
            Check(CodexMonitor.IsVerifiedOpenAiQuotaThread(id,parse(thread)),"Exact interactive OpenAI thread can use ordinary account quota");
            Check(!CodexMonitor.IsVerifiedOpenAiQuotaThread(id,parse(thread.Replace("openai","other"))),"Unknown provider cannot use account quota");
            Check(!CodexMonitor.IsVerifiedOpenAiQuotaThread(Guid.Parse(B),parse(thread)),"Mismatched thread rejected");
            var zero=Snapshot(now);zero.HasCredits=false;zero.UnlimitedCredits=false;zero.CreditBalance=0;
            Check(CodexMonitor.CanUseVerifiedAccountQuota(zero,now),"Fresh ordinary quota and zero credits permit verified fallback");
            zero.HasCredits=true;zero.CreditBalance=1;
            Check(!CodexMonitor.CanUseVerifiedAccountQuota(zero,now),"Paid balance cannot use ordinary account fallback");
            zero.HasCredits=false;zero.CreditBalance=0;zero.OrdinaryUsageAllowed=false;
            Check(!CodexMonitor.CanUseVerifiedAccountQuota(zero,now),"Explicit ordinary denial remains denied");
        }
        static void LiveQuotaFallback(long now)
        {
            long r5=now+18000,r7=now+604800;
            string primary="{\"usedPercent\":4,\"resetsAt\":"+r5+"}";
            string secondary="{\"usedPercent\":8,\"resetsAt\":"+r7+"}";
            string credits="{\"hasCredits\":false,\"unlimited\":false,\"balance\":\"0\"}";
            string response="{\"ordinaryUsageAllowed\":null,\"rateLimits\":{\"limitId\":\"codex\",\"spendControlReached\":false,\"primary\":"+primary+",\"secondary\":"+secondary+",\"credits\":"+credits+"}}";
            var d=new JavaScriptSerializer();
            Func<string,CodexSnapshot> read=delegate(string json)
            {
                var s=Snapshot(now);s.WeeklyBlocked=true;s.Used5hPct=100;s.UsedWeeklyPct=100;
                CodexMonitor.ApplySpendResponse(s,d.Deserialize<Dictionary<string,object>>(json),now);
                return s;
            };
            var live=read(response);
            Check(live.OrdinaryUsageAllowed==null&&CodexMonitor.CanDispatch(live,false,now)&&CodexMonitor.CanDispatch(live,true,now),
                  "Both fresh healthy live windows and explicit zero credits narrowly allow included-quota dispatch");
            Check(live.HasPrimaryQuota&&live.HasSecondaryQuota&&live.Used5hPct==4&&live.UsedWeeklyPct==8&&
                  live.Reset5hEpoch==r5&&live.ResetWeeklyEpoch==r7&&!live.WeeklyBlocked,
                  "Fresh live quota replaces stale exhausted log percentages, dates, and weekly blocked flag");
            Check(!CodexMonitor.CanDispatch(live,false,now+91)&&!CodexMonitor.CanDispatch(live,false,now-1),
                  "Fallback is never durable past freshness");
            var invalid=new[]
            {
                response.Replace(credits,credits.Replace("\"hasCredits\":false","\"hasCredits\":true").Replace("\"0\"","\"3\"")),
                response.Replace(credits,credits.Replace("\"hasCredits\":false,","")),
                response.Replace(credits,credits.Replace("\"unlimited\":false,","")),
                response.Replace(credits,credits.Replace("\"balance\":\"0\"","\"balance\":null")),
                response.Replace(credits,credits.Replace("\"balance\":\"0\"","\"balance\":\"-1\"")),
                response.Replace(primary,"null"),
                response.Replace(secondary,"null"),
                response.Replace(primary,primary.Replace(r5.ToString(),"null")),
                response.Replace(secondary,secondary.Replace(r7.ToString(),(now-1).ToString())),
                response.Replace(primary,primary.Replace("\"usedPercent\":4","\"usedPercent\":100")),
                response.Replace(secondary,secondary.Replace("\"usedPercent\":8","\"usedPercent\":100")),
                response.Replace("\"ordinaryUsageAllowed\":null","\"ordinaryUsageAllowed\":false"),
                response.Replace("\"spendControlReached\":false","\"spendControlReached\":true")
            };
            for(int i=0;i<invalid.Length;i++)
                Check(!CodexMonitor.CanDispatch(read(invalid[i]),false,now),"Fallback fails closed if any trusted condition is lost: "+i);
            string exhaustedPrimary=response.Replace(primary,primary.Replace("\"usedPercent\":4","\"usedPercent\":100"));
            string exhaustedSecondary=response.Replace(secondary,secondary.Replace("\"usedPercent\":8","\"usedPercent\":100"));
            Check(CodexMonitor.IsOrdinaryUsageBlocked(read(exhaustedPrimary),now)&&CodexMonitor.IsOrdinaryUsageBlocked(read(exhaustedSecondary),now),
                  "Authoritative fresh exhausted primary or secondary window with future reset is known blocked");
            Check(!CodexMonitor.IsOrdinaryUsageBlocked(read(exhaustedPrimary),now+91),
                  "Stale authoritative exhausted window is not a stop permission");
            Check(!CodexMonitor.IsOrdinaryUsageBlocked(read(exhaustedPrimary.Replace(r5.ToString(),(now-1).ToString())),now),
                  "Expired reset on exhausted window cannot authorize an interrupt");
            Check(!CodexMonitor.IsOrdinaryUsageBlocked(read(exhaustedPrimary.Replace("\"ordinaryUsageAllowed\":null","\"ordinaryUsageAllowed\":true")),now),
                  "Explicit authoritative ordinary permission overrides otherwise exhausted window");
            Check(!CodexMonitor.IsOrdinaryUsageBlocked(read(exhaustedPrimary.Replace("\"ordinaryUsageAllowed\":null","\"ordinaryUsageAllowed\":\"invalid\"")),now),
                  "Malformed permission flag cannot authorize stop via percentage inference");
        }
        static string Event(string type,string text)
        {
            var payload=new Dictionary<string,object>{{"type",type},{"message",text}};
            return new JavaScriptSerializer().Serialize(new Dictionary<string,object>{
                {"timestamp",DateTime.UtcNow.ToString("o")},{"type","event_msg"},{"payload",payload}})+"\n";
        }
        static void Receipts(string dir)
        {
            string p=Path.Combine(dir,"fixture-rollout.jsonl");
            var t=new ThreadInfo{Id=A,FilePath=p};
            const string text="Привіт 🌙\nsecond line";
            File.WriteAllText(p,Event("user_message",text),Utf8);
            long start=new FileInfo(p).Length;
            Check(!CodexMonitor.HasNewUserMessage(t,start,text),"Preexisting duplicate is not an acknowledgement");
            File.AppendAllText(p,Event("task_started",text)+Event("agent_message",text)+Event("user_message","another draft"),Utf8);
            Check(!CodexMonitor.HasNewUserMessage(t,start,text),"New turn/agent text/unrelated user text is not an acknowledgement");
            File.AppendAllText(p,Event("user_message",text),Utf8);
            Check(CodexMonitor.HasNewUserMessage(t,start,text),"Exact new user text confirms unicode and multiline");
        }
        static void Recipients(long now)
        {
            var cfg=Config(); cfg.AutoEnabled=true; cfg.OnlyOnLimit=true;cfg.BufferSec=30;
            var snap=Snapshot(now);
            var a=new ThreadInfo{Id=A,Title="QA alpha",State=ThreadStateKind.Limit5h,HitLimit=true,RetryEpoch=now-120};
            var b=new ThreadInfo{Id=B,Title="QA bravo",State=ThreadStateKind.Completed};
            var c=new ThreadInfo{Id=C,Title="QA unselected",State=ThreadStateKind.Limit5h};
            snap.Threads.AddRange(new[]{a,b,c});
            Check(CodexTrayApp.IsAutoRecipient(cfg,a,snap),"Selected limited destination is a reset recipient");
            Check(!CodexTrayApp.IsAutoRecipient(cfg,b,snap),"Only-on-limit excludes completed destination");
            Check(!CodexTrayApp.IsAutoRecipient(cfg,c,snap),"Unchecked destination excluded");
            cfg.OnlyOnLimit=false;
            Check(CodexTrayApp.IsAutoRecipient(cfg,b,snap),"Completed destination eligible when limit-only off");
            b.LastCompleteTs=DateTimeOffset.FromUnixTimeSeconds(now-40).ToString("o"); b.LastUserMsgTs=DateTimeOffset.FromUnixTimeSeconds(now-100).ToString("o");
            Check(CodexTrayApp.DueWindow(cfg,b,snap,now,null)==now-40,"Continuous completed chat need not wait for quota reset");
            string previousUser=b.LastUserMsgTs; b.LastUserMsgTs=DateTimeOffset.FromUnixTimeSeconds(now-10).ToString("o");
            Check(!CodexTrayApp.DueWindow(cfg,b,snap,now,null).HasValue,"A new queued user message supersedes prior completion");b.LastUserMsgTs=previousUser;
            b.LastAbortedTs=b.LastCompleteTs;Check(!CodexTrayApp.DueWindow(cfg,b,snap,now,null).HasValue,"Tied abort never resumes automatically");b.LastAbortedTs=null;
            Check(CodexTrayApp.AlreadyAttempted(new SentRecord{CompleteTs=b.LastCompleteTs},now-40,b,true),"Same completed turn cannot be duplicated");
            Check(CodexTrayApp.ReservationResetEpoch(cfg,b,now-40,null)==0L,"Continuous reservation does not pollute actual reset identity");
            Check(!CodexTrayApp.AlreadyAttempted(new SentRecord{ResetEpoch=now-45,CompleteTs=DateTimeOffset.FromUnixTimeSeconds(now-45).ToString("o")},now-40,b,true),"New completed turn eligible even within same reset and ten minutes");
            Check(CodexTrayApp.AlreadyAttempted(new SentRecord{PendingExistingDraft=true},now,b,true),"Continuous pending existing attachment blocks duplicate");
            var idle=new ThreadInfo{Id=B,State=ThreadStateKind.Idle};
            Check(CodexTrayApp.DueWindow(cfg,idle,snap,now,null)==1L && CodexTrayApp.AlreadyAttempted(new SentRecord(),1,idle,true),"Selected empty-history idle chat has one opportunity");
            idle.LastUserMsgTs=b.LastUserMsgTs;Check(!CodexTrayApp.DueWindow(cfg,idle,snap,now,null).HasValue,"Unfinished user event is not idle");
            var stopped=new ThreadInfo{Id=B,State=ThreadStateKind.Aborted,LastAbortedTs=b.LastCompleteTs};
            Check(!CodexTrayApp.DueWindow(cfg,stopped,snap,now,null).HasValue,"Manual stop is respected in continuous mode");
            snap.OrdinaryUsageAllowed=false;Check(!CodexTrayApp.DueWindow(cfg,b,snap,now,null).HasValue,"Continuous respects denied quota");snap.OrdinaryUsageAllowed=true;
            Check(CodexTrayApp.SameAutoTurnSnapshot(b,b)&&!CodexTrayApp.SameAutoTurnSnapshot(b,idle),"Exact turn snapshot required before sending");
            b.InProgress=true;b.State=ThreadStateKind.Working;
            Check(!CodexTrayApp.IsAutoRecipient(cfg,b,snap),"Do not interrupt running chat");
            Check(CodexTrayApp.DueWindow(cfg,a,snap,now,now-120).HasValue,"Elapsed reset + buffer + fresh normal quota permits dispatch");
            Check(!CodexTrayApp.DueWindow(cfg,a,snap,now-119,now-120).HasValue,"Wait for reset buffer");
            Check(CodexTrayApp.AlreadyAttempted(new SentRecord{PendingText="unconfirmed"},now),"No blind retry after an ambiguous send"); Check(CodexTrayApp.AlreadyAttempted(new SentRecord{ResetEpoch=now},now),"Confirmed window cannot be replayed"); cfg.AutoEnabled=false;
            Check(!CodexTrayApp.IsAutoRecipient(cfg,a,snap),"Disabled auto-send has no recipients");
            string oldTs="2026-12-28T05:10:00Z",newTs="2026-12-28T05:11:00Z";
            var confirmedOld=new SentRecord{ResetEpoch=now-18000,CompleteTs=oldTs};
            var sameLimit=new ThreadInfo{Id=A,HitLimit=true,LastCompleteTs=oldTs};
            Check(CodexTrayApp.AlreadyAttempted(confirmedOld,now,sameLimit),"Unchanged limited completion cannot replay at next reset");
            Check(!CodexTrayApp.AlreadyAttempted(confirmedOld,now,new ThreadInfo{Id=A,HitLimit=true,LastCompleteTs=newTs}),"New completion is eligible for a new reset");
            Check(CodexTrayApp.AlreadyAttempted(new SentRecord{ResetEpoch=now-100,CompleteTs=oldTs},now,new ThreadInfo{Id=A,HitLimit=true,LastCompleteTs=newTs}),"Same-window drift still blocks automatic replay");
            Check(CodexTrayApp.AlreadyAttempted(new SentRecord{ResetEpoch=0,CompleteTs=oldTs},now,sameLimit),"Manually confirmed unchanged completion blocks automatic replay");
            Check(!CodexTrayApp.AlreadyAttempted(confirmedOld,now,new ThreadInfo{Id=A,HitLimit=false,LastCompleteTs=oldTs}),"Non-limit completion not suppressed across windows");
            Check(CodexMonitor.IsRunningDaemonResponse("{\"status\":\"running\",\"appServerVersion\":\"0.180.0\"}") &&
                  !CodexMonitor.IsRunningDaemonResponse("{\"status\":\"stopped\"}") &&
                  !CodexMonitor.IsRunningDaemonResponse("random"),"Only verified running daemon is ready");
            Check(!CodexTrayApp.AlreadyAttempted(confirmedOld,now,new ThreadInfo{Id=A,HitLimit=true}),"Missing completion identity cannot guess duplicate");
            Check(CodexTrayApp.AlreadyAttempted(new SentRecord{PendingText="fixture"},now,sameLimit),"Pending receipt always blocks automatic replay");
        }
        static T Field<T>(PopupWindow p,string name) where T:class
        {
            var f=typeof(PopupWindow).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance);
            Check(f!=null,"Missing preview field "+name);
            return (T)f.GetValue(p);
        }
        static void Preview(long now)
        {
            // Regression: a historical rate-limit failure survives for automatic scheduling,
            // but an elapsed retry plus live ordinary quota must not keep showing "waiting 5h".
            {
                Loc.SetLanguage("en"); var resumedCfg=Config();
                var resumed=Snapshot(now); var hit=new ThreadInfo{Id=A,Title="Recovered fixture",HitLimit=true,State=ThreadStateKind.ReadyAfterLimit,RetryEpoch=now-120};
                resumed.Threads.Add(hit);
                Check(CodexMonitor.HasRecoveredLimit(hit,resumed,now),"Historical limit recovered after a past retry, even without observed event after restart");
                Check(CodexTrayApp.IsAutoRecipient(resumedCfg,hit,resumed)&&CodexTrayApp.DueWindow(resumedCfg,hit,resumed,now,null)==hit.RetryEpoch,"Recovered classification retains historical limit eligibility and reset identity");
                var resumedPopup=new PopupWindow(resumedCfg,false); resumedPopup.SelectAutomationTab(true); resumedPopup.UpdateSnapshot(resumed);
                Check(VisibleText(Field<StackPanel>(resumedPopup,"_chatListPanel").Children[0]).Contains("Ready to send"),"Recovered thread shows ready rather than stale five-hour wait");
                Check(resumedPopup.GetResetPreviewStatus(hit).Contains("eligibility check"),"Recovered preview uses the scheduler's due window");
                resumedCfg.SentHistory[A]=new SentRecord{ResetEpoch=hit.RetryEpoch.Value}; resumedPopup.UpdateSnapshot(resumed);
                Check(resumedPopup.GetResetPreviewStatus(hit).Contains("already sent"),"Recovered thread still deduplicates the actual past reset window");
                resumedCfg.SentHistory.Remove(A); resumed.QuotaObservedEpoch=now-120; resumedPopup.UpdateSnapshot(resumed);
                Check(!CodexMonitor.HasRecoveredLimit(hit,resumed,now)&&resumedPopup.GetResetPreviewStatus(hit).Contains("paused"),"Stale quota never labels a recovered historical limit ready");
                resumed.QuotaObservedEpoch=now; resumed.OrdinaryUsageAllowed=false;
                Check(!CodexMonitor.HasRecoveredLimit(hit,resumed,now),"Explicit ordinary-quota denial cannot be hidden behind historical reset");
                resumed.OrdinaryUsageAllowed=true; hit.RetryEpoch=now+120;
                Check(!CodexMonitor.HasRecoveredLimit(hit,resumed,now),"Future retry alone does not establish recovery");
                resumed.ObservedResetWindowEpoch=hit.RetryEpoch; resumed.ObservedResetAtEpoch=now-5;
                Check(CodexMonitor.HasRecoveredLimit(hit,resumed,now)&&!CodexTrayApp.DueWindow(resumedCfg,hit,resumed,now,resumed.ObservedResetWindowEpoch,resumed.ObservedResetAtEpoch).HasValue,"Verified early reset restores quota while preserving the configured send buffer");
                resumedPopup.Close();
            }
            Loc.SetLanguage("en"); var cfg=Config(); cfg.OnlyOnLimit=true;
            cfg.SetCommonMessage("shared fixture"); cfg.SetThreadMessage(B,"B fixture");
            var s=Snapshot(now);
            s.Threads.Add(new ThreadInfo{Id=A,Title="QA alpha",HitLimit=true,State=ThreadStateKind.Limit5h,RetryEpoch=now+120});
            s.Threads.Add(new ThreadInfo{Id=B,Title="QA bravo",State=ThreadStateKind.Completed});
            s.Threads.Add(new ThreadInfo{Id=C,Title="QA omitted",State=ThreadStateKind.Limit5h});
            // Build actual WPF controls offscreen. Do not Show, submit, Save, or invoke the credit toggle.
            var p=new PopupWindow(cfg,false); p.UpdateSnapshot(s);
            string reason="Paused: editor diagnostic "+new string('x',100);
            p.SetLogLine(reason);
            var status=Field<TextBlock>(p,"_logLine");
            Check(status.Text==reason&&status.TextWrapping==TextWrapping.Wrap&&Equals(status.ToolTip,reason),"Full pause reason visible and tooltip retains exact status");
            var list=Field<StackPanel>(p,"_recipientList");var scope=Field<ComboBox>(p,"_messageScope");
            var box=Field<TextBox>(p,"_msgBox");var credits=Field<CheckBox>(p,"_creditToggle");
            Check(list.Children.Count==2,"Exactly two selected chat rows, no unchecked third");
            string row0=((TextBlock)list.Children[0]).Text,row1=((TextBlock)list.Children[1]).Text;
            Check(row0.Contains("QA alpha")&&row0.Contains("reset"),"Preview names recipient awaiting reset: "+row0);
            Check(row1.Contains("QA bravo")&&row1.Contains("skipped"),"Preview names selected but ineligible recipient: "+row1);
            cfg.SentHistory[A]=new SentRecord{PendingText="shared fixture",PendingOffset=0};
            p.RefreshMessagePreview();
            Check(((TextBlock)list.Children[0]).Text.Contains("confirmation"),"Unconfirmed destination clearly marked as pending, not guaranteed");
            cfg.SentHistory[A]=new SentRecord{ResetEpoch=now+120};
            p.RefreshMessagePreview();
            Check(((TextBlock)list.Children[0]).Text.Contains("already sent"),"Already-sent recipient is not shown as queued again");
            cfg.SentHistory.Remove(A);p.RefreshMessagePreview();
            var row=Field<Grid>(p,"_individualScopeRow");
            Check(row.Visibility==Visibility.Collapsed && scope.Items.Count==1,"Shared mode hides individual selector");
            Check(credits.IsChecked==false,"Credit checkbox starts off");
            Same(box.Text,"shared fixture","Shared editor shows shared text");
            Check(box.Visibility==Visibility.Collapsed,"Inline editor collapsed in compact main panel");
            var preview=Field<TextBlock>(p,"_promptPreview");
            Same(preview.Text,"shared fixture","Compact prompt preview is exact for short text");
            Check(Field<Button>(p,"_editPrompt").IsEnabled,"Edit enabled for shared scope");
            Check(!p.IsPromptEditorOpen,"Offscreen panel does not open drawer unwarranted");
            var modal=(Grid)((Border)p.BuildPromptEditorPreview()).Child;
            var edit=(TextBox)((Border)modal.Children[1]).Child;
            var footer=(Grid)modal.Children[2];
            Check(edit.AcceptsReturn&&edit.AcceptsTab&&edit.TextWrapping==TextWrapping.Wrap,"Multiline wrapping drawer editor");
            Check(edit.VerticalScrollBarVisibility==ScrollBarVisibility.Auto,"Long text scrolls");
            Same(edit.Text,"shared fixture","Drawer editor initialized from selected scope");
            Check(footer.Children.Count==3&&((Button)footer.Children[1]).Content.ToString()=="Cancel"&&((Button)footer.Children[2]).Content.ToString()=="Done","Drawer offers Cancel and Done only, not Send");
            edit.Text="new first paragraph\r\n\r\n"+new string('x',10000);
            Check(((TextBlock)footer.Children[0]).Text.Contains(edit.Text.Length.ToString()),"Drawer editor live character count reflects multiline text");
            Same(cfg.GetCommonMessage(),"shared fixture","Unsaved edits never change shared state");
            Check(!PopupWindow.ApplyPromptEdit(cfg,null,"shared fixture","cancelled change",false),"Cancel leaves stored shared draft untouched");
            Same(cfg.GetCommonMessage(),"shared fixture","Cancelled shared editing does not save");
            Check(PopupWindow.ApplyPromptEdit(cfg,B,"B fixture","new B text",true),"Done commits only specified chat draft");
            Same(cfg.GetThreadMessageOverride(B),"new B text","Per-chat edited source saved");
            Same(cfg.GetCommonMessage(),"shared fixture","Done on individual target leaves shared draft untouched");
            Check(!PopupWindow.ApplyPromptEdit(cfg,B,"new B text","new B text",true),"Done with no changes is a no-op");
            cfg.SetThreadMessage(B,"B fixture");
            Check(Field<Button>(p,"_commonMode")!=null&&Field<Button>(p,"_individualMode")!=null,"Both segment controls exist");
            p.Close();
            // A second offscreen window avoids clicking a mode control that writes user config.
            cfg.UsePerChatMessages=true; p=new PopupWindow(cfg,false); p.UpdateSnapshot(s);
            list=Field<StackPanel>(p,"_recipientList");scope=Field<ComboBox>(p,"_messageScope");
            box=Field<TextBox>(p,"_msgBox");row=Field<Grid>(p,"_individualScopeRow");
            Check(row.Visibility==Visibility.Visible&&scope.Items.Count==2,"Individual mode shows exactly the two selected chats");
            Check(scope.Template!=null&&scope.ItemContainerStyle!=null&&scope.ItemContainerStyle.Triggers.Count>=2,
                "Chat selector uses custom styled rows and separate highlight/selection states");
            Check(!Field<Button>(p,"_inheritBtn").IsEnabled,"Reset disabled when no override exists");
            Same(box.Text,"continue","Individual mode never shows shared prompt as first chat text");
            scope.SelectedIndex=1;Same(box.Text,"B fixture","Second chat editor shows its own text");
            Check(Field<Button>(p,"_inheritBtn").IsEnabled,"Reset enabled only for actual individual override");
            cfg.MarkMessageConfirmed(B,"B fixture",true); p.RefreshMessagePreview();
            Same(box.Text,"continue","Visible editor updates after verified delivery");
            Check(!Field<Button>(p,"_inheritBtn").IsEnabled,"Reset disables after confirmation consumes override");
            Same(cfg.GetCommonMessage(),"shared fixture","Individual confirmation preserves shared UI draft");
            cfg.SelectedThreadIds.Clear();p.UpdateSnapshot(s);
            Check(list.Children.Count==1&&((TextBlock)list.Children[0]).Text.Contains("No recipients"),"Empty selection remains empty and explained");
            Check(box.IsReadOnly,"No selected chat: individual editor disabled");
            p.Close();
        }
        static ChatUsageSample Sample(string id,long ts,long tokens,string eid=null)
        {return new ChatUsageSample{ThreadId=id,UtcEpoch=ts,Tokens=tokens,EventId=eid};}
        static void UsageShares(long now)
        {
            bool partial;
            var metadata=new List<ThreadInfo>{new ThreadInfo{Id=A,Title="Same title",Project="First"},new ThreadInfo{Id=B,Title="Same title",Project="Second"},new ThreadInfo{Id=A,Title="Duplicate row"}};
            var input=new[]{Sample(A,now-100,30,"stable"),Sample(A,now-100,30,"stable"),Sample(B,now-1,70),Sample(A,now-101,999),Sample(B,now,999),Sample(B,now-4,0)};
            var rows=ChatUsage.Calculate(input,now-100,now,metadata,out partial);
            Check(rows.Count==2&&!partial,"Distinct UUIDs with identical titles; duplicate stable event counted once");
            Check(rows[0].ThreadId==B&&rows[0].Title=="Same title"&&rows[0].Project=="Second"&&rows[0].Tokens==70,"Ranked observed tokens without quota extrapolation");
            Check(rows[1].ThreadId==A&&rows[1].Title=="Same title"&&rows[1].Tokens==30,"Start inclusive, end exclusive, metadata duplicate harmless");
            Check(Math.Abs(rows[0].SharePct-70)<0.00001&&Math.Abs(rows[1].SharePct-30)<0.00001,"Observed local token shares add to 100");
            rows=ChatUsage.Calculate(new[]{Sample(A,now-5,20,"collision"),Sample(A,now-4,30,"collision"),Sample(B,now-5,50),Sample(C,now-5,0)},now-100,now,metadata,out partial);
            Check(partial&&rows.Count==1&&rows[0].ThreadId==B&&rows[0].SharePct==100,"Conflicting stable ID excluded, partial noted");
            rows=ChatUsage.Calculate(new[]{Sample(A,now-5,20),Sample(A,now-5,20),Sample(A,now-4,-10),Sample(C,now-4,60)},now-100,now,metadata,out partial);
            Check(partial&&rows.Count==2&&rows[1].Tokens==40&&rows[0].Title==C,"No guessed duplicate removal, invalid negative flagged, unknown UUID preserved");
            rows=ChatUsage.Calculate(null,now-100,now,metadata,out partial);
            Check(partial&&rows.Count==0,"Unknown log coverage has no fabricated zeros");
        }
        static long Epoch(DateTime utc)
        {
            return (long)(utc.ToUniversalTime()-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;
        }
        static void CalendarUsage(long now)
        {
            long start,end;
            var zone=TimeZoneInfo.CreateCustomTimeZone("Fixture+3",TimeSpan.FromHours(3),"Fixture+3","Fixture+3");
            long midnight=Epoch(new DateTime(2026,1,1,21,0,0,DateTimeKind.Utc));
            CodexMonitor.GetLocalDayUsageWindow(midnight+86399,zone,out start,out end);
            Check(start==midnight&&end==midnight+86400,"Daily window includes local midnight and excludes next midnight");
            bool partial;
            var rows=ChatUsage.Calculate(new[]{Sample(A,midnight-1,100),Sample(A,midnight,10),Sample(A,midnight+86399,20),Sample(A,midnight+86400,100)},start,end,null,out partial);
            Check(rows.Count==1&&rows[0].Tokens==30,"Yesterday and tomorrow excluded while both boundary-day events counted");
            CodexMonitor.GetLocalDayUsageWindow(midnight+86400,zone,out start,out end);
            Check(start==midnight+86400&&end==start+1,"At new local midnight yesterday disappears and as-of boundary is exact");
            CodexMonitor.GetLocalDayUsageWindow(midnight+60,zone,out start,out end);
            Check(start==midnight&&end==midnight+61,"Partial day includes current timestamp but does not count future records");
            var eastern=TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
            foreach(var day in new[]{new DateTime(2026,3,8),new DateTime(2026,11,1)})
            {
                var midnightUtc=TimeZoneInfo.ConvertTimeToUtc(day,eastern);
                var nextUtc=TimeZoneInfo.ConvertTimeToUtc(day.AddDays(1),eastern);
                CodexMonitor.GetLocalDayUsageWindow(Epoch(nextUtc)-1,eastern,out start,out end);
                Check(start==Epoch(midnightUtc)&&end==Epoch(nextUtc)&&end-start==(day.Month==3?23L*3600:25L*3600),
                      "Daily local window respects daylight-saving "+(day.Month==3?"short":"long")+" day");
            }
            var cache=typeof(CodexMonitor).GetNestedType("RolloutCacheEntry",BindingFlags.NonPublic);
            var entry=Activator.CreateInstance(cache,true);
            var usage=(List<ChatUsageSample>)cache.GetField("Usage",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).GetValue(entry);
            usage.Add(Sample(A,now-26*3600,1,"keep"));usage.Add(Sample(A,now-31*3600,2,"expire"));
            var seen=(Dictionary<string,long>)cache.GetField("SeenTokenEvents",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).GetValue(entry);
            seen["keep"]=now-26*3600;seen["expire"]=now-31*3600;
            typeof(CodexMonitor).GetMethod("PruneTokenUsage",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{entry,now});
            Check(usage.Count==1&&usage[0].Tokens==1&&seen.ContainsKey("keep")&&!seen.ContainsKey("expire"),"Cache retains >26h for long local days and prunes old events/replay dedupe keys");
        }
        static void ExpandedLanguages(long now)
        {
            var langs=Loc.SupportedLanguages;
            Check(langs.Length==7&&new HashSet<string>(langs).Count==7,"Language menu declares seven distinct supported choices");
            string[] codes={"es","pt-br","de","fr"};
            string[] defaults={"contin\u00faa","continue","weiter","continue"};
            string[] cultures={"es-ES","pt-BR","de-DE","fr-FR"};
            var prior=Thread.CurrentThread.CurrentUICulture;
            try
            {
                for(int i=0;i<codes.Length;i++)
                {
                    Loc.SetLanguage(codes[i]);Check(Loc.Mode==codes[i]&&Loc.LanguageCode==codes[i]&&Array.IndexOf(langs,codes[i])>=0,
                        "Language mode accepted: "+codes[i]);
                    Check(!string.IsNullOrEmpty(Loc.GetLanguageName(codes[i]))&&Loc.GetLanguageName(codes[i])!=Loc.GetLanguageName("en"),"Language picker exposes distinct human label");
                    var c=Config();Same(c.GetMessageForThread(A),defaults[i],"Default continuation matches "+codes[i]);
                    c.SetCommonMessage("shared draft");c.MarkMessageConfirmed(A,"shared draft",false);
                    Same(c.GetMessageForThread(A),defaults[i],"Confirmed chat defaults to active locale");
                    Same(c.GetMessageForThread(B),"shared draft","Other chat retains custom draft across language");
                    Thread.CurrentThread.CurrentUICulture=new CultureInfo(cultures[i]);Loc.SetLanguage("auto");
                    Same(Loc.LanguageCode,codes[i],"Auto Windows locale selects "+codes[i]);
                    var popup=new PopupWindow(c,false);popup.SelectAutomationTab(true);popup.UpdateSnapshot(Snapshot(now));
                    var cancelDone=(Grid)((Border)popup.BuildPromptEditorPreview()).Child;
                    var footer=(Grid)cancelDone.Children[2];
                    string cancel=((Button)footer.Children[1]).Content.ToString(),done=((Button)footer.Children[2]).Content.ToString();
                    Check(cancel!="Cancel"&&done!="Done"&&cancel!=done,"Drawer localized in "+codes[i]);
                    popup.Close();
                }
                Loc.SetLanguage("pt");Same(Loc.LanguageCode,"pt-br","Portuguese legacy alias resolves Brazilian locale");
            }
            finally{Thread.CurrentThread.CurrentUICulture=prior;Loc.SetLanguage("en");}
        }
        static void TokenEvents(long now)
        {
            var monitor=new CodexMonitor();
            var cacheType=typeof(CodexMonitor).GetNestedType("RolloutCacheEntry",BindingFlags.NonPublic);
            var entry=Activator.CreateInstance(cacheType,true);
            var reader=typeof(CodexMonitor).GetMethod("ProcessEventLine",BindingFlags.Instance|BindingFlags.NonPublic);
            var usage=cacheType.GetField("Usage",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
            Check(reader!=null&&usage!=null,"Production token parser is exercised");
            Action<long,long,long> report=delegate(long epoch,long total,long delta){
                string ts=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(epoch).ToString("o");
                string line="{\"timestamp\":\""+ts+"\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"total_tokens\":"+total+"},\"last_token_usage\":{\"total_tokens\":"+delta+"}}}}";
                reader.Invoke(monitor,new object[]{line,entry,DateTime.UtcNow});
            };
            report(now-300,100,10);report(now-299,100,10);report(now-298,130,30);
            report(now-297,130,30);report(now-296,200,30);
            report(now-295,5,5);report(now-294,25,20);
            var samples=(List<ChatUsageSample>)usage.GetValue(entry); long sum=0;
            foreach(var x in samples){sum+=x.Tokens;Check(x.UtcEpoch>=now-300&&x.UtcEpoch<=now,"Observed event timestamp retained");}
            Check(sum==90&&samples.Count==4,"Repeated cumulative counter snapshots and rollback do not double count; gap not fabricated");
            entry=Activator.CreateInstance(cacheType,true);
            report(now-75,100,10);report(now-65,130,30);
            report(now-75,100,10);report(now-65,130,30);
            samples=(List<ChatUsageSample>)usage.GetValue(entry);sum=0;foreach(var x in samples)sum+=x.Tokens;
            Check(sum==40&&samples.Count==2,"Replayed non-adjacent token reports are counted only once");
        }
        static void HistoricalRetryEvidence()
        {
            // Exact synthetic analogue of the observed time-only completion. The
            // date comes from this rollout's typed quota, never the current clock.
            long reset=1798453693, end=reset-4*3600-23*60;
            DateTime dt=DateTimeOffset.FromUnixTimeSeconds(end).UtcDateTime;
            string msg="You have hit your usage limit. Try again at "+DateTimeOffset.FromUnixTimeSeconds(reset).LocalDateTime.ToString("h:mm tt",CultureInfo.InvariantCulture)+".";
            string code="usage_limit_exceeded";
            Func<string,string,DateTime?,DateTime?,double?,long?,double?,long?,long?> retry=CodexMonitor.RecoverTimeOnlyRetry;
            Check(retry(code,msg,dt,dt.AddSeconds(-1),99,reset,31,reset+6*86400)==reset,"Same-rollout near-exhausted typed primary reset corroborates time only");
            Check(!retry(code,msg,dt,dt.AddSeconds(1),99,reset,31,reset+6*86400).HasValue,"Future quota observation cannot attest completion");
            Check(!retry(code,msg,dt,dt.AddSeconds(-121),99,reset,31,reset+6*86400).HasValue,"Old quota observation cannot attest completion");
            Check(!retry(code,msg,dt,dt.AddSeconds(-1),98,reset,31,reset+6*86400).HasValue,"Primary not exhausted enough");
            Check(!retry(code,msg,dt,dt.AddSeconds(-1),100,reset,99,reset+6*86400).HasValue,"Ambiguous weekly limit must not be primary");
            Check(!retry(code,msg,dt,dt.AddSeconds(-1),99,reset,null,reset+6*86400).HasValue,"Missing secondary window fails closed");
            Check(!retry(code,msg,dt,dt.AddSeconds(-1),99,reset,31,end-1).HasValue,"Elapsed secondary window fails closed");
            Check(!retry(code,msg,dt,dt.AddSeconds(-1),99,reset+60,31,reset+6*86400).HasValue,"Wrong minute cannot match observed local reset");
            Check(!retry(code,"Try again at 0:28 PM",dt,dt.AddSeconds(-1),99,reset,31,reset+6*86400).HasValue,"Malformed clock fails closed");
            Check(!retry("other",msg,dt,dt.AddSeconds(-1),99,reset,31,reset+6*86400).HasValue,"Only typed usage-limit failure permits inference");
            Check(!retry(code,msg,dt,dt.AddSeconds(-1),99,reset+7*3600,31,reset+6*86400).HasValue,"Distant/reset not primary fails closed");
            DateTime localMidnight=new DateTime(2026,12,29,0,1,13,DateTimeKind.Local);
            long midnight=new DateTimeOffset(localMidnight).ToUnixTimeSeconds(); DateTime midnightEnd=DateTimeOffset.FromUnixTimeSeconds(midnight-3600).UtcDateTime;
            Check(retry(code,"Try again at 12:01 AM",midnightEnd,midnightEnd.AddSeconds(-1),99,midnight,31,midnight+6*86400)==midnight,"Midnight uses authoritative event date, not current day");

            var cacheType=typeof(CodexMonitor).GetNestedType("RolloutCacheEntry",BindingFlags.NonPublic);
            var reader=typeof(CodexMonitor).GetMethod("ProcessEventLine",BindingFlags.Instance|BindingFlags.NonPublic);
            var monitor=new CodexMonitor(); var entry=Activator.CreateInstance(cacheType,true);
            var field=cacheType.GetField("LastCompleteRetryEpoch");
            Func<long,string> iso=x=>DateTimeOffset.FromUnixTimeSeconds(x).ToString("o",CultureInfo.InvariantCulture);
            Func<long,long,string> quota=(when,ep)=>"{\"type\":\"event_msg\",\"timestamp\":\""+iso(when)+"\",\"payload\":{\"type\":\"token_count\",\"rate_limits\":{\"limit_id\":\"codex\",\"primary\":{\"used_percent\":99,\"window_minutes\":300,\"resets_at\":"+ep+"},\"secondary\":{\"used_percent\":31,\"window_minutes\":10080,\"resets_at\":"+(reset+6*86400)+"}}}}";
            string complete="{\"type\":\"event_msg\",\"timestamp\":\""+iso(end)+"\",\"payload\":{\"type\":\"task_complete\",\"error\":{\"codex_error_info\":\"usage_limit_exceeded\",\"message\":\""+msg+"\"}}}";
            Action<string> read=line=>reader.Invoke(monitor,new object[]{line,entry,DateTime.UtcNow});
            read(quota(end-1,reset));
            // Actual server interleaves a separate quota bucket with null windows.
            read("{\"type\":\"event_msg\",\"timestamp\":\""+iso(end)+"\",\"payload\":{\"type\":\"token_count\",\"rate_limits\":{\"limit_id\":\"premium\",\"primary\":null,\"secondary\":null}}}");
            read(complete);
            Check((long?)field.GetValue(entry)==reset,"Separate premium heartbeat cannot overwrite ordinary historical retry");
            read(quota(reset+120,reset+5*3600)); Check((long?)field.GetValue(entry)==reset,"Later window cannot overwrite completed retry");
            read("{\"type\":\"event_msg\",\"timestamp\":\""+iso(reset+121)+"\",\"payload\":{\"type\":\"task_complete\"}}"); Check(field.GetValue(entry)==null,"New completion clears old retry identity");
            entry=Activator.CreateInstance(cacheType,true);read(quota(end-1,reset));
            read("{\"type\":\"event_msg\",\"timestamp\":\""+iso(end-1)+"\",\"payload\":{\"type\":\"token_count\",\"rate_limits\":{\"limit_id\":\"codex\",\"primary\":{\"used_percent\":99}}}}");read(complete);
            Check(field.GetValue(entry)==null,"Incomplete latest quota cannot borrow earlier paired fields");
            entry=Activator.CreateInstance(cacheType,true);read(quota(end-1,reset).Replace("\"window_minutes\":300","\"window_minutes\":10080"));read(complete);
            Check(field.GetValue(entry)==null,"Unexpected window duration cannot attest primary reset");
            var cfg=Config();cfg.AutoEnabled=true;cfg.OnlyOnLimit=true;cfg.BufferSec=60;
            var ti=new ThreadInfo{Id=A,HitLimit=true,State=ThreadStateKind.ReadyAfterLimit,RetryEpoch=reset,LastCompleteTs=iso(end)};
            var snap=Snapshot(reset+59);snap.Reset5hEpoch=reset+5*3600;snap.OrdinaryUsageAllowed=true;
            Check(!CodexTrayApp.DueWindow(cfg,ti,snap,reset+59,null).HasValue,"Restart/no observed reset still respects old authoritative buffer");
            snap=Snapshot(reset+60);snap.Reset5hEpoch=reset+5*3600;snap.OrdinaryUsageAllowed=true;
            Check(CodexTrayApp.DueWindow(cfg,ti,snap,reset+60,null)==reset,"Restart/no observed reset dispatches after old buffer, not new window");
            Check(CodexTrayApp.AlreadyAttempted(new SentRecord{ResetEpoch=reset-86400,CompleteTs=ti.LastCompleteTs},reset,ti),"Same completion still deduplicated");
            snap.OrdinaryUsageAllowed=false;Check(!CodexTrayApp.DueWindow(cfg,ti,snap,reset+60,null).HasValue,"Fresh denial still blocks historical retry");
            snap.OrdinaryUsageAllowed=true;ti.RetryEpoch=null;Check(!CodexTrayApp.DueWindow(cfg,ti,snap,reset+60,null).HasValue,"Unknown old retry never guesses future new window");
        }

        static void Metadata(string dir)
        {
            string path=Path.Combine(dir,"meta-fixture.jsonl");
            var monitor=new CodexMonitor();
            var fn=typeof(CodexMonitor).GetMethod("GetMeta",BindingFlags.NonPublic|BindingFlags.Instance);
            var type=fn.ReturnType;
            Func<object,string,bool> flag=delegate(object entry,string name){
                return (bool)type.GetField(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).GetValue(entry);
            };
            Func<string,string,string> meta=delegate(string typeName,string source){
                return "{\"type\":\""+typeName+"\",\"payload\":{\"id\":\""+A+"\""+(source==null?"":",\"source\":"+source)+"}}";
            };
            Func<string,bool,object> probe=delegate(string json,bool freshMonitor){
                File.WriteAllText(path,json,Utf8);
                return fn.Invoke(freshMonitor?new CodexMonitor():monitor,new object[]{path});
            };
            Check(!flag(probe("",false),"IsInteractive"),"Not-yet-written metadata is not a valid recipient");
            var exec=probe(meta("session_meta","\"exec\""),false);
            Check(!flag(exec,"IsInteractive")&&flag(exec,"IsNoninteractive"),"Empty header is retried and exec source cannot dispatch");
            var child=probe(meta("session_meta","{\"subagent\":{}}"),true);
            Check(!flag(child,"IsInteractive")&&flag(child,"IsSubagent"),"Agent child session is not an interactive recipient");
            Check(!flag(probe(meta("session_meta",null),true),"IsInteractive"),"Missing source is never treated as interactive");
            Check(!flag(probe(meta("session_meta","\"future-unknown\""),true),"IsInteractive"),"Unknown source is not dispatchable");
            Check(!flag(probe(meta("event_msg","\"cli\""),true),"IsInteractive"),"Non-metadata record cannot masquerade as interactive");
            Check(flag(probe(meta("session_meta","\"cli\""),true),"IsInteractive"),"Known interactive CLI is recognized");
            Check(flag(probe(meta("session_meta","\"vscode\""),true),"IsInteractive"),"Known interactive desktop session is recognized");
        }
        static void UsageUi(long now)
        {
            Loc.SetLanguage("en");
            var cfg=Config();
            var s=Snapshot(now);
            s.ChatUsageStartEpoch=now-500;s.ChatUsageEndEpoch=now;s.ChatUsagePartial=true;
            s.ChatUsageRows=ChatUsage.Calculate(new[]{Sample(A,now-30,30),Sample(B,now-5,70)},now-500,now,new[]{new ThreadInfo{Id=A,Title="Duplicate name",Project="first"},new ThreadInfo{Id=B,Title="Duplicate name",Project="second"}});
            s.TotalObservedTokens=100;
            var p=new PopupWindow(cfg,false);p.UpdateSnapshot(s);
            var panel=Field<StackPanel>(p,"_usageRowsPanel");
            Check(panel.Children.Count==2,"Usage tile per chat including repeated names");
            Check(Field<TextBlock>(p,"_usageCoverage").Text.Contains("Partial data"),"Coverage disclaimer visible");
            string dayLabel=Field<TextBlock>(p,"_usageCoverage").Text;
            Check(!System.Text.RegularExpressions.Regex.IsMatch(dayLabel,@"\b\d{1,2}:\d{2}\b"),
                "Daily usage coverage uses a calendar date, never misleading hourly time window");
            Check(Field<TextBlock>(p,"_usageTotal").Text.Contains("100"),"Total observed local tokens visible");
            var tile=(Border)panel.Children[0];var content=(StackPanel)tile.Child;var track=(Border)content.Children[2];var meter=(Grid)track.Child;
            Check(Math.Abs(meter.ColumnDefinitions[0].Width.Value-70)<0.001&&Math.Abs(meter.ColumnDefinitions[1].Width.Value-30)<0.001,"Usage bar proportions reflect observed shares");
            Check(Field<TextBlock>(p,"_weekBarLeft").Text.Contains("32%"),"Weekly bar reports consumed not remaining");
            var bar=Field<Border>(p,"_bar7Fill");var barTrack=Field<Border>(p,"_bar7Track");
            var root=(FrameworkElement)p.Content;root.Measure(new Size(408,double.PositiveInfinity));root.Arrange(new Rect(0,0,408,root.DesiredSize.Height));
            p.UpdateSnapshot(s);
            Check(Math.Abs(bar.Width-(barTrack.ActualWidth>10?barTrack.ActualWidth:150)*0.32)<0.01,"Weekly fill is consumed fraction");
            var style=Field<Button>(p,"_btnStyle");var auto=Field<Button>(p,"_btnAutostart");var exit=Field<Button>(p,"_btnExit");
            Check(Math.Abs(style.ActualWidth-auto.ActualWidth)<=1&&Math.Abs(style.ActualWidth-exit.ActualWidth)<=1&&style.ActualWidth>20,"Footer actions equal width after real layout");
            var noData=Snapshot(now);
            p.UpdateSnapshot(noData);
            Check(panel.Children.Count==1&&((TextBlock)panel.Children[0]).Text.Contains("No observed tokens"),"No local token evidence does not fabricate a zero-share row");
            Check(Field<TextBlock>(p,"_usageTotal").Text=="—","Unknown observed amount shown as dash");
            var one=Snapshot(now);one.HasPrimaryQuota=false;p.UpdateSnapshot(one);
            Check(Field<TextBlock>(p,"_pct5Big").Text.IndexOfAny("0123456789".ToCharArray())<0 &&
                  Field<Border>(p,"_bar5Fill").Width==0 &&
                  Field<TextBlock>(p,"_resetSubText").Text.IndexOfAny("0123456789".ToCharArray())<0,
                  "Missing primary window shows unknown quota, empty bar and no reset, even with cached numbers");
            Check(Field<TextBlock>(p,"_weekBarLeft").Text.Contains("32%")&&Field<TextBlock>(p,"_weekBarRight").Text.Length>0,
                  "Weekly quota remains visible without a primary window");
            one.HasPrimaryQuota=true;one.HasSecondaryQuota=false;p.UpdateSnapshot(one);
            Check(Field<TextBlock>(p,"_pct5Big").Text.Contains("78%")&&Field<Border>(p,"_bar5Fill").Width>0,
                  "Observed primary quota remains visible without a weekly window");
            Check(Field<TextBlock>(p,"_weekBarLeft").Text.IndexOfAny("0123456789".ToCharArray())<0 &&
                  Field<Border>(p,"_bar7Fill").Width==0 && Field<TextBlock>(p,"_weekBarRight").Text.Length==0,
                  "Missing weekly window doesn't display a percentage, bar or stale reset");
            Same(Field<TextBlock>(p,"_planText").Text,"No data","Unknown plan is not displayed as an inferred subscription");
            p.Close();
        }
        static void ConcurrentEditor()
        {
            Loc.SetLanguage("en");
            foreach(bool separate in new[]{false,true})
            {
                var c=Config();c.SelectedThreadIds=new List<string>{A};c.UsePerChatMessages=separate;
                string target=separate?A:null;
                if(separate)c.SetThreadMessage(A,"old");else c.SetCommonMessage("old");
                c.MarkMessageConfirmed(A,"old",separate);
                Check(!PopupWindow.ApplyPromptEdit(c,target,"old","old",true)&&c.GetMessageForThread(A)=="continue",
                    "Unchanged Done does not resurrect acknowledged draft in "+(separate?"individual":"shared")+" mode");
                Check(!PopupWindow.ApplyPromptEdit(c,target,"old","new",false)&&c.GetMessageForThread(A)=="continue",
                    "Cancel preserves concurrent confirmation");
                Check(PopupWindow.ApplyPromptEdit(c,target,"old","new",true)&&c.GetMessageForThread(A)=="new",
                    "Changed Done commits a fresh draft after confirmation");
                c.MarkMessageConfirmed(A,"old",separate);
                Same(c.GetMessageForThread(A),"new","Late confirmation of previous draft does not consume new edit");
            }
        }
        static void DrawerLayout()
        {
            bool left,overlay;double maxHeight;
            Rect work=new Rect(0,0,1600,900);
            Rect panel=new Rect(120,250,384,600);
            Rect p=PopupWindow.PlacePromptDrawer(work,panel,460,340,out left,out overlay,out maxHeight);
            Check(!left&&!overlay&&Math.Abs(p.Left-panel.Right-10)<0.01&&Math.Abs(p.Top-panel.Top)<0.01,
                  "Integrated drawer expands right of stationary main panel when space allows");
            Check(work.Contains(p)&&maxHeight<=work.Bottom-p.Top+0.01,"Right drawer is clipped to work area, not monitor limits");
            panel=new Rect(1140,250,384,600);
            p=PopupWindow.PlacePromptDrawer(work,panel,460,340,out left,out overlay,out maxHeight);
            Check(left&&!overlay&&Math.Abs(panel.Left-p.Right-10)<0.01&&Math.Abs(p.Top-panel.Top)<0.01,
                  "At right screen edge drawer opens left without moving panel");
            Check(work.Contains(p),"Left drawer fits work area");
            work=new Rect(-100,30,640,700);panel=new Rect(25,70,384,640);
            p=PopupWindow.PlacePromptDrawer(work,panel,460,430,out left,out overlay,out maxHeight);
            Check(overlay&&work.Contains(p)&&panel.Contains(p),"Narrow work area uses bounded overlay, never shifts panel");
            work=new Rect(-1920,40,1920,1000);panel=new Rect(-510,720,384,300);
            p=PopupWindow.PlacePromptDrawer(work,panel,900,520,out left,out overlay,out maxHeight);
            Check(work.Contains(p)&&p.Height<=work.Height,"Negative monitor origin and oversized content remain within work area");
        }
        static void IntegratedEditor(long now)
        {
            Loc.SetLanguage("en");
            var cfg=Config();
            cfg.SetCommonMessage("old shared");
            cfg.SetThreadMessage(B,"old individual");
            var s=Snapshot(now);
            s.Threads.Add(new ThreadInfo{Id=A,Title="First chat"});
            s.Threads.Add(new ThreadInfo{Id=B,Title="Second chat"});
            var popup=new PopupWindow(cfg,false);popup.UpdateSnapshot(s);
            int sendRequests=0; popup.ContinueNowRequested+=delegate{sendRequests++;};
            var content=popup.Content as FrameworkElement;
            content.Measure(new Size(400,1000));content.Arrange(new Rect(0,0,400,content.DesiredSize.Height));
            popup.OpenPromptEditor();
            Check(popup.IsPromptEditorOpen,"Open creates an in-window editor");
            var edit=Field<TextBox>(popup,"_drawerEditor");
            Check(edit!=null&&Window.GetWindow(edit)==popup,"Prompt editor is part of same WPF Window, never separate dialog");
            Same(edit.Text,"old shared","Drawer initializes shared draft");
            edit.Text="Changed but not saved";
            Same(cfg.GetCommonMessage(),"old shared","Editing draft does not publish or persist before Done");
            popup.ClosePromptEditor(false);
            Check(!popup.IsPromptEditorOpen&&sendRequests==0,"Cancel closes integrated drawer and never sends");
            Same(cfg.GetCommonMessage(),"old shared","Cancel preserves previous shared draft");
            popup.OpenPromptEditor();edit=Field<TextBox>(popup,"_drawerEditor");
            double shortHeight=Field<Border>(popup,"_promptDrawer").Height;
            edit.Text="First line\r\n"+new string('x',10000);
            Check(Field<Border>(popup,"_promptDrawer").Height>=shortHeight&&Field<Border>(popup,"_promptDrawer").Height<=510.01&&edit.VerticalScrollBarVisibility==ScrollBarVisibility.Auto,
                  "Long text grows editor only to bounded height with internal scrolling");
            string expected=edit.Text;
            popup.ClosePromptEditor(true);
            Check(!popup.IsPromptEditorOpen&&sendRequests==0,"Done saves and collapses same window with no submit side effect");
            Same(cfg.GetCommonMessage(),expected,"Done stores complete long shared draft in memory");
            Same(cfg.GetThreadMessageOverride(B),"old individual","Done on shared mode never touches hidden per-chat draft");
            popup.Close();
            cfg.UsePerChatMessages=true;
            popup=new PopupWindow(cfg,false);popup.UpdateSnapshot(s);
            popup.ContinueNowRequested+=delegate{sendRequests++;};
            Field<ComboBox>(popup,"_messageScope").SelectedIndex=1;
            content=popup.Content as FrameworkElement;
            content.Measure(new Size(400,1000));content.Arrange(new Rect(0,0,400,content.DesiredSize.Height));
            popup.OpenPromptEditor();edit=Field<TextBox>(popup,"_drawerEditor");
            Same(edit.Text,"old individual","Individual drawer opens selected chat, not global text");
            edit.Text="Changed individual";
            popup.ClosePromptEditor(true);
            Same(cfg.GetThreadMessageOverride(B),"Changed individual","Individual Done updates only selected chat");
            Same(cfg.GetCommonMessage(),expected,"Individual Done does not replace global text");
            Check(cfg.GetThreadMessageOverride(A)==null&&sendRequests==0,"Individual Done does not change sibling message or send");
            popup.Close();
        }
        static void DrawerPreviewPositions()
        {
            Loc.SetLanguage("en");
            var p=new PopupWindow(Config(),false);
            p.SelectAutomationTab(true);p.Left=900;p.Top=100;
            var root=(FrameworkElement)p.Content;
            var core=Field<Border>(p,"_rootBorder");
            Action measure=delegate{root.Measure(new Size(p.Width,1000));root.Arrange(new Rect(0,0,p.Width,root.DesiredSize.Height));root.UpdateLayout();};
            measure();double startLeft=p.Left,startWidth=p.Width,coreLeft=p.Left+core.TranslatePoint(new Point(0,0),root).X;
            foreach(bool onLeft in new[]{false,true})
            {
                p.OpenPromptEditorPreview(onLeft);measure();
                Check(p.IsPromptEditorOpen&&p.PromptDrawerOnLeft==onLeft&&!p.PromptDrawerOverlay,"Preview uses requested integrated side");
                Check(Window.GetWindow(Field<TextBox>(p,"_drawerEditor"))==p,"Preview shows actual integrated editor");
                Check(Math.Abs(p.Left+core.TranslatePoint(new Point(0,0),root).X-coreLeft)<0.01,
                    "Core screen position is stationary when expanding "+(onLeft?"left":"right"));
                Check(p.Width>startWidth&&core.ActualWidth==384,"Only editor side adds width");
                p.ClosePromptEditor(false);measure();
                Check(Math.Abs(p.Left-startLeft)<0.01&&Math.Abs(p.Width-startWidth)<0.01&&Math.Abs(p.Left+core.TranslatePoint(new Point(0,0),root).X-coreLeft)<0.01,
                    "Closing integrated drawer preserves original screen position and width");
            }
            p.Close();
        }
        static void ChatViewport(long now)
        {
            Loc.SetLanguage("en");
            var cfg=Config();
            var s=Snapshot(now);
            foreach(string id in new[]{A,B,C,"44444444-4444-4444-4444-444444444444","55555555-5555-5555-5555-555555555555"})
                s.Threads.Add(new ThreadInfo{Id=id,Title="Synthetic chat "+id.Substring(0,1)});
            var p=new PopupWindow(cfg,false);
            p.SelectAutomationTab(true);p.UpdateSnapshot(s);
            var list=Field<StackPanel>(p,"_chatListPanel");
            var scroll=(ScrollViewer)LogicalTreeHelper.GetParent(list);
            var content=(FrameworkElement)p.Content;
            content.Measure(new Size(408,1000));content.Arrange(new Rect(0,0,408,content.DesiredSize.Height));
            content.UpdateLayout();
            Check(scroll.CanContentScroll&&list.Children.Count==5,"Five logical rows in a scrollable viewport");
            var present=(FrameworkElement)scroll.Template.FindName("PART_ScrollContentPresenter",scroll);
            Check(present!=null&&present.ActualHeight>=140&&present.ActualHeight<=144.01&&Math.Abs(scroll.ViewportHeight-3)<0.01,
                  "Three full logical chat rows visible at the top");
            scroll.ScrollToVerticalOffset(1);
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background,new Action(delegate{}));
            content.UpdateLayout();
            Check(Math.Abs(scroll.VerticalOffset-1)<0.01,"Scrolling advances one complete row");
            int full=0,partial=0;
            foreach(FrameworkElement child in list.Children)
            {
                var top=child.TranslatePoint(new Point(0,0),present).Y;
                double bottom=top+child.ActualHeight;
                if(top>=-0.01&&bottom<=present.ActualHeight+0.01)full++;
                else if(top<present.ActualHeight-0.01&&bottom>0.01)partial++;
            }
            Check(full==3&&partial==0,"Non-top scroll offset still shows 3 complete rows with none cut in half");
            p.Close();
        }
        static void CreditStopUi(long now)
        {
            Loc.SetLanguage("en");
            var cfg=Config();cfg.AutoEnabled=true;cfg.AllowCredits=false;
            var s=Snapshot(now);s.OrdinaryUsageAllowed=false;
            var working=new ThreadInfo{Id=A,Title="Selected active chat",InProgress=true,State=ThreadStateKind.Working};
            var waiting=new ThreadInfo{Id=B,Title="Selected limited chat",HitLimit=true,State=ThreadStateKind.Limit5h};
            s.AnySelectedWorking=true;s.AnySelectedLimit5h=true;
            s.Threads.Add(working);s.Threads.Add(waiting);s.Threads.Add(new ThreadInfo{Id=C,Title="Unselected",InProgress=true,State=ThreadStateKind.Working});
            var p=new PopupWindow(cfg,false);p.SelectAutomationTab(true);p.UpdateSnapshot(s);
            var badge=Field<TextBlock>(p,"_statusBadgeText");var card=Field<TextBlock>(p,"_creditState");
            var list=Field<StackPanel>(p,"_chatListPanel");
            Check(badge.Text.Contains("Paused")&&badge.Text.Contains("credits off")&&card.Text.Contains("waiting for reset"),
                  "Fresh ordinary-quota denial displays paused credits-off state");
            Check(p.GetResetPreviewStatus(working).Contains("stop unconfirmed")&&VisibleText(list.Children[0]).Contains("stop unconfirmed"),
                  "Selected active task says stop unconfirmed until actual verified outcome");
            Check(p.GetResetPreviewStatus(waiting).Contains("waiting for reset"),"Selected limited chat is paused awaiting included quota");
            Check(!VisibleText(list.Children[2]).Contains("stop unconfirmed"),"Unselected active task is never presented as stopping");
            cfg.AutoEnabled=false;p.UpdateSnapshot(s);
            Check(!badge.Text.Contains("Paused")&&p.GetResetPreviewStatus(working)=="auto off"&&!VisibleText(list.Children[0]).Contains("stop unconfirmed"),
                  "Master switch OFF removes automatic stop indications");
            Check(card.Text.Contains("waiting for reset"),"Credits-off card still describes inability to start paid continuation");
            cfg.AutoEnabled=true;cfg.AllowCredits=true;p.UpdateSnapshot(s);
            Check(!badge.Text.Contains("Paused")&&!p.GetResetPreviewStatus(working).Contains("stop unconfirmed"),"Opting into credits stops stop-pending display");
            cfg.AllowCredits=false;s.QuotaObservedEpoch=now-100;p.UpdateSnapshot(s);
            Check(!badge.Text.Contains("Paused")&&card.Text.Contains("quota unverified")&&!p.GetResetPreviewStatus(working).Contains("stop unconfirmed"),
                  "Stale backend data displays unknown quota instead of claiming interruption");
            s=Snapshot(now);s.Threads.Add(working);s.Threads.Add(waiting);p.UpdateSnapshot(s);
            Check(!badge.Text.Contains("Paused")&&!card.Text.Contains("quota unverified")&&!p.GetResetPreviewStatus(working).Contains("stop unconfirmed"),
                  "Fresh ordinary-quota access restores normal controls");
            p.Close();
        }
        static string VisibleText(DependencyObject root)
        {
            var label=root as TextBlock;
            if(label!=null)return label.Text+" ";
            var sb=new StringBuilder();foreach(object child in LogicalTreeHelper.GetChildren(root))
            {
                var node=child as DependencyObject;if(node!=null)sb.Append(VisibleText(node));
            }
            return sb.ToString();
        }
        static void WidgetWindows(long now)
        {
            Loc.SetLanguage("en");
            var cfg=Config();cfg.MemoryOnly=true;cfg.SetLayoutMode(WidgetLayoutMode.Stacked);cfg.ShowLabels=true;
            var w=new WidgetWindow(cfg,false);
            var host=(Grid)typeof(WidgetWindow).GetField("_contentHost",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(w);
            var tip=(TextBlock)typeof(WidgetWindow).GetField("_tooltipText",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(w);
            var s=Snapshot(now);s.HasPrimaryQuota=false;w.UpdateSnapshot(s);
            var txt=VisibleText(host);
            Check(txt.Contains("7d")&&txt.Contains("68%")&&!txt.Contains("78%")&&!txt.Contains("100%"),
                  "Stacked widget shows weekly remaining and never fills in unavailable primary quota");
            Check(tip.Text.Contains("Weekly: 68% left")&&!tip.Text.Contains("78%"),"Widget tooltip uses weekly remaining only");
            cfg.ShowUsedQuota=true;w.ApplyConfigChanges();txt=VisibleText(host);
            Check(txt.Contains("32%")&&!txt.Contains("68%")&&!txt.Contains("100%"),"Used display shows weekly consumed and primary unknown remains unknown");
            Check(tip.Text.Contains("Weekly used: 32%")&&!tip.Text.Contains("68%"),"Used mode tooltip updates on switching");
            s.HasPrimaryQuota=true;w.UpdateSnapshot(s);txt=VisibleText(host);
            Check(txt.Contains("22%")&&txt.Contains("32%"),"Both widget windows use selected spent mode");
            cfg.ShowUsedQuota=false;w.ApplyConfigChanges();txt=VisibleText(host);
            Check(txt.Contains("78%")&&txt.Contains("68%"),"Switching back restores both remaining percentages");
            s.HasPrimaryQuota=true;s.HasSecondaryQuota=false;w.UpdateSnapshot(s);txt=VisibleText(host);
            Check(txt.Contains("78%")&&!txt.Contains("68%")&&!txt.Contains("0%"),"Pill updates to primary available, weekly unknown");
            Check(tip.Text.Contains("78%")&&!tip.Text.Contains("68%"),"Tooltip does not present previous weekly value");
            var blank=new CodexSnapshot{EmptyReason="no_folder"};w.UpdateSnapshot(blank);
            Check(tip.Text.Contains("folder not found"),"Widget names missing folder honestly");
            blank.EmptyReason="no_sessions";w.UpdateSnapshot(blank);
            Check(tip.Text.Contains("no chats yet"),"Changed empty reason refreshes cached tooltip");
            w.Close();
        }
        static void PetData(string dir)
        {
            string p=Path.Combine(dir,"pet-fixture.json");
            Check(CodexPet.ReadSelection(p)==null,"No state file does not fabricate current pet");
            File.WriteAllText(p,"{\"scope\":{\"last-observed-cloud-pet-selection-v1\":{\"test-owner\":\"rocky\"}}}",Utf8);
            Check(CodexPet.ReadSelection(p)=="rocky","Known selected built-in pet resolved");
            File.WriteAllText(p,"{\"scope\":{\"last-observed-cloud-pet-selection-v1\":{\"test-owner\":\"rocky\",\"another\":\"seedy\"}}}",Utf8);
            Check(CodexPet.ReadSelection(p)==null,"Multiple owner records fail closed");
            File.WriteAllText(p,"{\"scope\":{\"last-observed-cloud-pet-selection-v1\":{\"test-owner\":\"fictitious\"}}}",Utf8);
            Check(CodexPet.ReadSelection(p)==null,"Unknown pet ID fail closed");
            File.WriteAllText(p,"{malformed",Utf8);
            Check(CodexPet.ReadSelection(p)==null,"Malformed JSON fails safely");
            File.WriteAllText(p,"{\"scope\":{\"last-observed-cloud-pet-selection-v1\":{\"test-owner\":\"rocky\"}},\"other\":{\"last-observed-cloud-pet-selection-v1\":{\"test-owner\":\"seedy\"}}}",Utf8);
            Check(CodexPet.ReadSelection(p)==null,"Multiple selection dictionaries fail closed");
            Loc.SetLanguage("en");var popup=new PopupWindow(Config(),false);
            popup.SetPetPreview(null);Check(Field<FrameworkElement>(popup,"_petFallback").Visibility==Visibility.Visible&&Field<TextBlock>(popup,"_petName").Visibility==Visibility.Collapsed,"No pet data displays Codex fallback without fake name");
            popup.SetPetPreview(new CodexPetInfo{Id="rocky",Name="Rocky"});
            Check(Field<TextBlock>(popup,"_petName").Text=="Rocky"&&Field<FrameworkElement>(popup,"_petFallback").Visibility==Visibility.Visible,"Known name and missing artwork are separately represented");
            popup.Close();
        }
        // Write only a temporary synthetic fixture. The code under test opens its own
        // read-only connection; keeping this writer open also exercises uncheckpointed WAL.
        [DllImport("winsqlite3.dll", CallingConvention=CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
        [DllImport("winsqlite3.dll", CallingConvention=CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr db);
        [DllImport("winsqlite3.dll", CallingConvention=CallingConvention.Cdecl)]
        private static extern int sqlite3_exec(IntPtr db,byte[] sql,IntPtr callback,IntPtr arg,IntPtr error);
        static void FixtureSql(IntPtr db,string sql)
        {
            if(sqlite3_exec(db,Utf8.GetBytes(sql+"\0"),IntPtr.Zero,IntPtr.Zero,IntPtr.Zero)!=0)
                throw new Exception("Could not prepare SQLite pet test fixture");
        }
        static void PetDatabase(string dir)
        {
            string path=Path.Combine(dir,"pet-fixture.sqlite");
            string ownerA=new string('a',64),ownerB=new string('b',64);
            string activeKey="electron-renderer-content-owner",petKey="last-observed-cloud-pet-selection-v1";
            IntPtr db=IntPtr.Zero;
            try
            {
                Check(CodexPet.ReadDatabaseSelection(path)==null&&!File.Exists(path),"Missing SQLite pet database is never created by reader");
                if(sqlite3_open_v2(Utf8.GetBytes(path+"\0"),out db,6,IntPtr.Zero)!=0)
                    throw new Exception("Could not open synthetic SQLite pet test fixture");
                FixtureSql(db,"PRAGMA journal_mode=WAL;CREATE TABLE settings(scope TEXT,key TEXT,value TEXT);"+
                    "INSERT INTO settings VALUES('electron-owner-atoms:"+ownerB+"','"+petKey+"','{\"u\":\"seedy\"}');"+
                    "INSERT INTO settings VALUES('global','"+activeKey+"','\""+ownerA+"\"');");
                Check(CodexPet.ReadDatabaseSelection(path)==null,"No cross-owner fallback when active selection is missing");
                string scope="'electron-owner-atoms:"+ownerA+"'";
                FixtureSql(db,"INSERT INTO settings VALUES("+scope+",'"+petKey+"','{\"u\":\"hoots\"}');");
                Same(CodexPet.ReadDatabaseSelection(path),"hoots","Fresh active owner read from WAL, not first owner's selection");
                FixtureSql(db,"UPDATE settings SET value='\""+ownerB+"\"' WHERE scope='global';");
                Same(CodexPet.ReadDatabaseSelection(path),"seedy","Account switch reads new active owner");
                FixtureSql(db,"INSERT INTO settings SELECT * FROM settings WHERE scope='global';");
                Check(CodexPet.ReadDatabaseSelection(path)==null,"Duplicate active-owner rows are ambiguous");
                FixtureSql(db,"DELETE FROM settings WHERE scope='global';INSERT INTO settings VALUES('global','"+activeKey+"','\""+ownerA+"\"');"+
                    "INSERT INTO settings SELECT * FROM settings WHERE scope="+scope+";");
                Check(CodexPet.ReadDatabaseSelection(path)==null,"Duplicate selection rows are ambiguous");
                FixtureSql(db,"DELETE FROM settings WHERE scope="+scope+";INSERT INTO settings VALUES("+scope+",'"+petKey+"','{\"u\":\"rocky\",\"v\":\"seedy\"}');");
                Check(CodexPet.ReadDatabaseSelection(path)==null,"Multiple pet selections never choose an arbitrary owner");
                FixtureSql(db,"UPDATE settings SET value='{\"u\":null}' WHERE scope="+scope+";");
                Check(CodexPet.ReadDatabaseSelection(path)==null,"Disabled pet does not resurrect previously active pet");
                FixtureSql(db,"UPDATE settings SET value='broken' WHERE scope="+scope+";");
                Check(CodexPet.ReadDatabaseSelection(path)==null,"Malformed pet selection fails closed");
                FixtureSql(db,"UPDATE settings SET value='\"not-a-valid-owner\"' WHERE scope='global';");
                Check(CodexPet.ReadDatabaseSelection(path)==null,"Malformed active owner ignored");
            }
            finally { if(db!=IntPtr.Zero) sqlite3_close(db); }
        }
        static void PetVisibility(string dir)
        {
            string path=Path.Combine(dir,"config.toml");
            Action<string> write=delegate(string toml){File.WriteAllText(path,toml,Utf8);};
            write("[desktop]\nselected-avatar-id = \"hoots\"\n");
            Same(CodexPet.ResolveSelection(dir),"hoots","Desktop selection without explicit hidden flag is shown");
            write("[desktop]\nselected-avatar-id = \"hoots\"\navatar-overlay-pet-visible = false\n");
            Check(CodexPet.ResolveSelection(dir)==null,"Disabled companion never shows stale selected art");
            write("[desktop]\navatar-overlay-pet-visible = true\nselected-avatar-id = \"rocky\"\n");
            Same(CodexPet.ResolveSelection(dir),"rocky","Explicit visible desktop pet is resolved");
            write("[desktop]\nselected-avatar-id = \"custom-unknown\"\n");
            Check(CodexPet.ResolveSelection(dir)==null,"Unknown desktop pet cannot alias a different sprite");
            write("[other]\navatar-overlay-pet-visible = false\n[desktop]\nselected-avatar-id = \"hoots\"\n");
            Same(CodexPet.ResolveSelection(dir),"hoots","Unrelated TOML table cannot hide active pet");
            File.WriteAllText(Path.Combine(dir,".codex-global-state.json"),"{\"scope\":{\"last-observed-cloud-pet-selection-v1\":{\"test-owner\":\"seedy\"}}}",Utf8);
            write("[desktop]\navatar-overlay-pet-visible = false\n");
            Check(CodexPet.ResolveSelection(dir)==null,"Hidden setting outranks an otherwise valid old selection");
            write("[desktop]\nselected-avatar-id = \"rocky\"\navatar-overlay-pet-visible = true\n");
            Same(CodexPet.ResolveSelection(dir),"rocky","Explicit desktop selection is preferred to stale cloud cache");
        }
        static void BuildPetArchive(string path,int width,int height,bool ambiguous)
        {
            var bmp=System.Windows.Media.Imaging.BitmapSource.Create(width,height,96,96,System.Windows.Media.PixelFormats.Bgra32,null,new byte[width*height*4],width*4);
            var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            byte[] data;
            using(var stream=new MemoryStream()){encoder.Save(stream); data=stream.ToArray();}
            string entry="{\"size\":"+data.Length+",\"offset\":\"0\"}";
            string entries="\"rocky-spritesheet-v1.webp\":"+entry;
            if(ambiguous) entries+=",\"rocky-spritesheet-v2.webp\":"+entry;
            byte[] json=Utf8.GetBytes("{\"files\":{\"webview\":{\"files\":{\"assets\":{\"files\":{"+entries+"}}}}}}");
            using(var file=File.Create(path))using(var writer=new BinaryWriter(file)){
                writer.Write((uint)4);writer.Write((uint)(json.Length+8));writer.Write((uint)(json.Length+4));writer.Write((uint)json.Length);
                writer.Write(json);writer.Write(data);
            }
        }
        static void PetArtwork(string dir)
        {
            string p=Path.Combine(dir,"pet-assets-fixture.asar");
            Check(CodexPet.ReadIcon(p,"rocky")==null,"Missing asset archive falls back safely");
            BuildPetArchive(p,1536,208,false);
            var frame=CodexPet.ReadIcon(p,"rocky") as System.Windows.Media.Imaging.BitmapSource;
            Check(frame!=null&&frame.IsFrozen&&frame.PixelWidth==192&&frame.PixelHeight==208,"Synthetic ASAR image cropped & frozen without reading actual pet artwork");
            Check(CodexPet.ReadIcon(p,"seedy")==null,"Unmatched selected sprite does not choose another pet");
            BuildPetArchive(p,1536,208,true);
            Check(CodexPet.ReadIcon(p,"rocky")==null,"Ambiguous matching sprite assets fail closed");
            BuildPetArchive(p,32,32,false);
            Check(CodexPet.ReadIcon(p,"rocky")==null,"Unsupported sprite geometry rejected");
        }
        static void LocalizedPillSpacing()
        {
            var cfg=Config();cfg.SetLayoutMode(WidgetLayoutMode.Stacked);cfg.ShowLabels=true;
            var palette=Palette.Create(false);
            foreach(string lang in Loc.SupportedLanguages)
            {
                Loc.SetLanguage(lang);
                foreach(double used in new double[]{0,100,68})
                {
                    var snap=new CodexSnapshot{HasRateLimits=true,HasPrimaryQuota=true,HasSecondaryQuota=true,
                        Used5hPct=used,UsedWeeklyPct=100-used};
                    var host=new Grid{UseLayoutRounding=true};
                    WidgetWindow.PopulateContent(host,snap,cfg,palette);
                    var probe=new Border{BorderThickness=new Thickness(1),Child=host,UseLayoutRounding=true};
                    probe.Measure(new Size(double.PositiveInfinity,40));
                    double w=Math.Ceiling(probe.DesiredSize.Width)+2;
                    probe.Arrange(new Rect(0,0,w,40));probe.UpdateLayout();
                    double? right=null;
                    foreach(Grid row in host.Children)
                    {
                        TextBlock label=(TextBlock)row.Children[1], value=(TextBlock)row.Children[2];
                        var l=label.TranslatePoint(new Point(0,0),probe);var v=value.TranslatePoint(new Point(0,0),probe);
                        Check(v.X-(l.X+label.ActualWidth)>=5,"Localized stacked gap "+lang+" "+used);
                        Check(v.X+value.ActualWidth<=w-1&&value.ActualWidth>0,"Localized value fits "+lang+" "+used);
                        if(right.HasValue)Check(Math.Abs(right.Value-(v.X+value.ActualWidth))<=1,"Right align percentage "+lang);
                        right=v.X+value.ActualWidth;
                    }
                    if(lang=="uk")Same(((TextBlock)((Grid)host.Children[1]).Children[1]).Text,"7 дн","Ukrainian week uses localized abbreviation");
                }
            }
            Loc.SetLanguage("en");
        }
        static void CustomFallbackImage(string dir)
        {
            string input=Path.Combine(dir,"portrait-source.png"),jpeg=Path.Combine(dir,"portrait-source.jpg"),
                output=Path.Combine(dir,"portrait-copy.png"),invalid=Path.Combine(dir,"portrait-invalid.png");
            try
            {
                var pixels=new byte[320*192*4];
                for(int p=0;p<pixels.Length;p+=4) { pixels[p]=64; pixels[p+1]=128; pixels[p+2]=240; pixels[p+3]=255; }
                var image=System.Windows.Media.Imaging.BitmapSource.Create(320,192,96,96,System.Windows.Media.PixelFormats.Bgra32,null,pixels,320*4);
                var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                using(var file=File.Create(input)) png.Save(file);
                var jpg=new System.Windows.Media.Imaging.JpegBitmapEncoder();
                jpg.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                using(var file=File.Create(jpeg)) jpg.Save(file);
                Check(CustomPortrait.Import(input,output),"Custom fallback image imported to separate local file");
                var art=CustomPortrait.Load(output);
                Check(art!=null&&art.IsFrozen&&art.PixelWidth==192&&art.PixelHeight==192,"Image center-cropped, bounded, and frozen");
                Check(CustomPortrait.Load(jpeg)!=null,"JPEG accepted by bounded decoder");
                var custom=CustomPortrait.FallbackFrom(null,output);
                Check(custom!=null&&custom.IsCustomImage&&custom.Icon!=null&&custom.Name==null,"Unavailable pet has custom picture without misleading pet name");
                var actual=new CodexPetInfo{Id="hoots",Name="Hoots",Icon=art};
                Check(object.ReferenceEquals(CustomPortrait.FallbackFrom(actual,output),actual),"Real available pet art has priority");
            var pillCfg=Config(); pillCfg.SetLayoutMode(WidgetLayoutMode.Horizontal);
            var pillHost=new Grid(); var palette=Palette.Create(false); var emptySnap=new CodexSnapshot();
            WidgetWindow.PopulateContent(pillHost,emptySnap,pillCfg,palette,actual.Icon);
            var pillRow=(StackPanel)pillHost.Children[0]; var pillImage=pillRow.Children[0] as Image;
            Check(pillImage!=null&&ReferenceEquals(pillImage.Source,actual.Icon)&&pillImage.Width==16&&pillImage.Height==16,"Horizontal widget uses selected pet at fixed icon geometry");
            WidgetWindow.PopulateContent(pillHost,emptySnap,pillCfg,palette,custom.Icon);
            Check(ReferenceEquals(((Image)((StackPanel)pillHost.Children[0]).Children[0]).Source,custom.Icon),"Horizontal widget uses custom fallback portrait");
            WidgetWindow.PopulateContent(pillHost,emptySnap,pillCfg,palette);
            Check(!(((StackPanel)pillHost.Children[0]).Children[0] is Image),"No portrait restores default Codex glyph");
                Check(CustomPortrait.FallbackFrom(new CodexPetInfo{Id="hoots",Name="Hoots"},output).IsCustomImage,"Missing decoded pet art uses custom fallback");
                byte[] original=File.ReadAllBytes(output);
                File.WriteAllBytes(invalid,new byte[]{1,2,3,4,5});
                Check(!CustomPortrait.Import(invalid,output)&&Convert.ToBase64String(File.ReadAllBytes(output))==Convert.ToBase64String(original),
                    "Corrupt image rejected without replacing previous custom image");
                byte[] huge=File.ReadAllBytes(input); huge[16]=0x7f; File.WriteAllBytes(invalid,huge);
                Check(CustomPortrait.Load(invalid)==null,"Excessive claimed PNG dimension rejected before decoding");
                using(var file=File.Create(invalid)) file.SetLength(17L*1024*1024);
                Check(CustomPortrait.Load(invalid)==null,"Excessive compressed file rejected");
                Check(CustomPortrait.Import(jpeg,output)&&CustomPortrait.Load(output)!=null,"Replacement saves refreshed local PNG");
                Check(CustomPortrait.Clear(output)&&CustomPortrait.Clear(output)&&!File.Exists(output),"Reset is idempotent");
                Check(CustomPortrait.FallbackFrom(null,output)==null&&File.Exists(input),"After reset neutral default is restored, original image intact");
                foreach(string lang in Loc.SupportedLanguages)
                {
                    Loc.SetLanguage(lang);
                    var caption=Loc.T("Картинка без питомца","Image without a pet","Зображення без улюбленця");
                    Check(!string.IsNullOrEmpty(caption)&&(lang=="en"||caption!="Image without a pet"),"Custom image menu localized: "+lang);
                }
                Loc.SetLanguage("en");
            }
            finally { foreach(string p in new[]{input,jpeg,output,invalid}) File.Delete(p); }
        }
        static void ButtonContentCenters()
        {
            var popup=new PopupWindow(Config(),false);
            try
            {
                foreach(bool light in new[]{false,true})
                {
                    popup.SetTheme(light);
                    foreach(string name in new[]{"_btnStyle","_btnAutostart","_btnExit","_btnStacked","_btnIv1","_limitsNav"})
                    {
                        var btn=Field<Button>(popup,name);
                        btn.ApplyTemplate();
                        btn.Measure(new Size(112,btn.Height));
                        btn.Arrange(new Rect(0,0,112,btn.Height));
                        btn.UpdateLayout();
                        var bd=btn.Template.FindName("bd",btn) as Border;
                        var presenter=bd==null?null:bd.Child as ContentPresenter;
                        Check(presenter!=null,"Centered button has its template presenter: "+name);
                        Check(presenter.RenderTransform.Value.IsIdentity,"No manual translation on content: "+name);
                        Check(presenter.HorizontalAlignment==HorizontalAlignment.Center&&presenter.VerticalAlignment==VerticalAlignment.Center,"Both axes aligned center: "+name);
                        var point=presenter.TranslatePoint(new Point(0,0),btn);
                        Check(Math.Abs(point.Y+presenter.ActualHeight/2-btn.ActualHeight/2)<=0.5,"Actual vertical layout center: "+name);
                        Check(Math.Abs(point.X+presenter.ActualWidth/2-btn.ActualWidth/2)<=0.5,"Actual horizontal layout center: "+name);
                    }
                }
            }
            finally { popup.Close(); }
        }
        static void VisibleRollouts(string dir)
        {
            string root=Path.Combine(dir,"visible-rollouts");
            Directory.CreateDirectory(root);
            var owned=new List<string>();
            var names=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            var ids=new List<string>();
            DateTime stamp=DateTime.UtcNow;
            Func<string,string,FileInfo> add=delegate(string id,string source)
            {
                string path=Path.Combine(root,"rollout-"+owned.Count+"-"+id+".jsonl");
                File.WriteAllText(path,"{\"type\":\"session_meta\",\"payload\":{\"id\":\""+id+"\",\"cwd\":\"C:\\\\Test\",\"source\":"+source+"}}\n",Utf8);
                File.SetLastWriteTimeUtc(path,stamp.AddMinutes(-owned.Count));
                owned.Add(path);
                return new FileInfo(path);
            };
            try
            {
                var files=new List<FileInfo>();
                // The user had 58 service sessions in the latest 60; also test >60 services.
                for(int i=0;i<75;i++) files.Add(add(Guid.NewGuid().ToString("D"),i%3==0?"{\"subagent\":{}}":"\"exec\""));
                string review=Guid.NewGuid().ToString("D");
                names[review]="Guardian review";
                files.Add(add(review,"\"vscode\""));
                for(int i=0;i<24;i++)
                {
                    string id=Guid.NewGuid().ToString("D"); ids.Add(id);
                    files.Add(add(id,"\"vscode\""));
                    if(i==0) files.Add(add(id,"\"vscode\"")); // duplicate rollout for the same chat
                }
                var monitor=new CodexMonitor();
                var ordinary=monitor.SelectVisibleRollouts(files,new HashSet<string>(),20,names);
                Check(ordinary.Count==20,"20 ordinary chats survive more than 60 newer CLI/subagent sessions");
                Check(ordinary[0].Name.Contains(ids[0])&&ordinary[19].Name.Contains(ids[19]),"Newest 20 unique interactive IDs in order, not the guardian review or duplicates");
                var selected=new HashSet<string>{ids[0],ids[23],Guid.NewGuid().ToString("D")};
                var pinned=monitor.SelectVisibleRollouts(files,selected,20,names);
                Check(pinned.Count==21&&pinned[20].Name.Contains(ids[23]),"Selected older chat remains visible beyond the ordinary cap");
                Check(monitor.SelectVisibleRollouts(files.GetRange(0,75),selected,20,names).Count==0,"Service-only files never become recipients, even for missing selections");
                Check(monitor.SelectVisibleRollouts(files,new HashSet<string>{ids[23]},0,names).Count==1,"Selected interactive chat is preserved independently of recent cap");
                var remaining=new List<FileInfo>(files);
                remaining.RemoveAll(delegate(FileInfo f){return f.Name.Contains(ids[23]);});
                Check(monitor.SelectVisibleRollouts(remaining,selected,20,names).Count==20,"Removed rollout is not resurrected by selection or cached metadata");
            }
            finally
            {
                foreach(string file in owned) if(File.Exists(file)) File.Delete(file);
                if(Directory.Exists(root)) Directory.Delete(root);
            }
        }
        static void DeletedSelections(string dir)
        {
            string home=Path.Combine(dir,"selection-home"), sessions=Path.Combine(home,"sessions"), archive=Path.Combine(home,"archived_sessions");
            Directory.CreateDirectory(sessions); Directory.CreateDirectory(archive);
            string dbPath=Path.Combine(home,"state_5.sqlite"); IntPtr db=IntPtr.Zero;
            var owned=new List<string>();
            try
            {
                Check(sqlite3_open_v2(Utf8.GetBytes(dbPath+"\0"),out db,6,IntPtr.Zero)==0,"Synthetic selection state DB created");
                FixtureSql(db,"CREATE TABLE threads(id TEXT PRIMARY KEY, archived INTEGER); INSERT INTO threads VALUES ('"+B+"',0);");
                sqlite3_close(db);db=IntPtr.Zero;
                string old=Path.Combine(archive,"rollout-2025-01-01-"+C+".jsonl");File.WriteAllText(old,"{}");owned.Add(old);File.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddDays(-100));
                for(int i=0;i<65;i++) { string f=Path.Combine(sessions,"rollout-"+Guid.NewGuid().ToString("D")+".jsonl");File.WriteAllText(f,"{}");owned.Add(f); }
                var homes=new List<string>{home};HashSet<string> all;bool complete;
                var recent=CodexMonitor.FindRecentRollouts(homes,60,out all,out complete);
                Check(complete&&recent.Count==60&&all.Count==66&&all.Contains(C),"Full archive inventory retains selected chat outside 60-row cap");
                var missing=CodexMonitor.FindConfirmedMissingSelections(new[]{A,B,C,"not-a-uuid"},homes,all,complete);
                Check(missing.Count==1&&missing.Contains(A),"Only confirmed deleted UUID removed; DB-only and archived chats kept");
                Check(CodexMonitor.FindConfirmedMissingSelections(new[]{A},homes,all,false).Count==0,"Partial inventory never removes a selection");
                Check(CodexMonitor.FindConfirmedMissingSelections(new[]{A},new List<string>{home,Path.Combine(dir,"absent-home")},all,true).Count==0,"Missing database in another home is unknown");
                Check(CodexMonitor.FindConfirmedMissingSelections(new[]{B},homes,all,true).Count==0,"Database-only chat is retained");
                var cfg=Config();cfg.CodexHomePath=home;cfg.SelectedThreadIds=new List<string>{A,B,C};cfg.SetThreadMessage(A,"keep draft");cfg.SentHistory[A]=new SentRecord{PendingText="keep receipt",PendingOffset=12};
                var snap=new CodexSnapshot{SelectionScanHome=home,ConfirmedMissingSelections=missing};
                snap.Threads.Add(new ThreadInfo{Id=A});Check(CodexTrayApp.PruneConfirmedMissingSelections(cfg,snap)==0,"Visible result supersedes negative evidence");snap.Threads.Clear();
                cfg.CodexHomePath=home+"-changed";Check(CodexTrayApp.PruneConfirmedMissingSelections(cfg,snap)==0,"Stale configured home result cannot remove selections");cfg.CodexHomePath=home;
                Check(CodexTrayApp.PruneConfirmedMissingSelections(cfg,snap)==1&&!cfg.SelectedThreadIds.Contains(A)&&cfg.SelectedThreadIds.Contains(B)&&cfg.SelectedThreadIds.Contains(C),"Exact confirmed missing selection pruned without removing survivors");
                Check(cfg.GetThreadMessageOverride(A)=="keep draft"&&cfg.SentHistory[A].PendingText=="keep receipt","Cleanup never erases draft or receipt history");
                Check(CodexTrayApp.PruneConfirmedMissingSelections(cfg,snap)==0,"Repeated cleanup is idempotent");
                string odd=Path.Combine(sessions,"unexpected.jsonl");File.WriteAllText(odd,"{}");owned.Add(odd);
                CodexMonitor.FindRecentRollouts(homes,60,out all,out complete);Check(!complete,"Noncanonical rollout name prevents absence inference");
            }
            finally { if(db!=IntPtr.Zero) sqlite3_close(db);foreach(string f in owned) if(File.Exists(f))File.Delete(f);foreach(string f in new[]{dbPath,dbPath+"-wal",dbPath+"-shm",dbPath+"-journal"})if(File.Exists(f))File.Delete(f);if(Directory.Exists(sessions))Directory.Delete(sessions);if(Directory.Exists(archive))Directory.Delete(archive);if(Directory.Exists(home))Directory.Delete(home); }
        }
        [STAThread] public static int Main(string[] args)
        {
            try { if(args.Length!=1) return 2; var dir=args[0];
                Messages(dir); Credits(CodexMonitor.NowEpoch()); ParseCreditData(CodexMonitor.NowEpoch()); Receipts(dir); Recipients(CodexMonitor.NowEpoch()); Preview(CodexMonitor.NowEpoch()); UsageShares(CodexMonitor.NowEpoch()); TokenEvents(CodexMonitor.NowEpoch()); UsageUi(CodexMonitor.NowEpoch()); ButtonContentCenters(); PetData(dir); PetArtwork(dir);
                PetDatabase(dir); PetVisibility(dir); Metadata(dir); ConcurrentEditor(); DrawerLayout(); IntegratedEditor(CodexMonitor.NowEpoch()); DrawerPreviewPositions(); ChatViewport(CodexMonitor.NowEpoch()); CalendarUsage(CodexMonitor.NowEpoch()); ExpandedLanguages(CodexMonitor.NowEpoch()); WidgetWindows(CodexMonitor.NowEpoch()); DispatchReservation(CodexMonitor.NowEpoch()); RunningStop(CodexMonitor.NowEpoch()); VerifiedTurnIdentity(); BudgetStopResume(dir,CodexMonitor.NowEpoch()); EarlyReset(CodexMonitor.NowEpoch()); CreditStopUi(CodexMonitor.NowEpoch()); LiveQuotaFallback(CodexMonitor.NowEpoch()); DraftRouteIdentity(); ComposerReadiness(); DraftReservationStorage(dir,CodexMonitor.NowEpoch()); NativeDraftReceipt(dir);
                HistoricalRetryEvidence(); VisibleRollouts(dir); DeletedSelections(dir);
                Check(DraftTransport.IsVerifiedPaddingValue("\n",true),"Exact trailingBreak plus a single provider newline is empty");
                Check(DraftTransport.IsVerifiedPaddingValue("\r",true)&&DraftTransport.IsVerifiedPaddingValue(" ",true),"Only one-character whitespace is accepted as structural padding");
                Check(!DraftTransport.IsVerifiedPaddingValue("\n",false)&&!DraftTransport.IsVerifiedPaddingValue("x",true)&&!DraftTransport.IsVerifiedPaddingValue("  ",true)&&!DraftTransport.IsVerifiedPaddingValue(null,true),"No structural marker, real text, multiple whitespace or missing value cannot infer blank");
                var menuTransition=new TrayMenuTransition();
                int first=menuTransition.Begin(); Check(menuTransition.Pending,"Right click queues exactly one menu generation");
                menuTransition.Cancel();Check(!menuTransition.TryCommit(first)&&!menuTransition.Pending,"Rapid left cancels stale pending menu");
                int second=menuTransition.Begin();int third=menuTransition.Begin();Check(!menuTransition.TryCommit(second)&&menuTransition.Pending,"A stale generation cannot consume newer right click");
                Check(menuTransition.TryCommit(third)&&!menuTransition.Pending&&!menuTransition.TryCommit(third),"Latest gesture commits exactly once");
                int fourth=menuTransition.Begin();menuTransition.Cancel();Check(!menuTransition.TryCommit(fourth),"Right toggle or modal transition cancels queued menu");
                string pickRoot=Path.Combine(dir,"picker-fixture");Directory.CreateDirectory(pickRoot);
                string home=Path.Combine(pickRoot,".codex");string sessions=Path.Combine(home,"sessions");Directory.CreateDirectory(sessions);
                string normalized;Check(CodexMonitor.TryNormalizeSelectedCodexHome(home,out normalized)&&normalized==home,"Folder picker accepts actual Codex home");
                Check(CodexMonitor.TryNormalizeSelectedCodexHome(sessions,out normalized)&&normalized==home,"Selecting sessions normalizes to the data home");
                Check(CodexMonitor.TryNormalizeSelectedCodexHome(pickRoot,out normalized)&&normalized==home,"Selecting containing folder resolves nested Codex home");
                string wrong=Path.Combine(dir,"not-codex");Directory.CreateDirectory(wrong);
                Check(!CodexMonitor.TryNormalizeSelectedCodexHome(wrong,out normalized)&&normalized=="","Unrelated directory cannot replace existing Codex home");
                Check(!CodexMonitor.TryNormalizeSelectedCodexHome(null,out normalized)&&normalized=="","Cancelled/empty selection has no valid data home");
                var dialogOwner=new CodexTrayApp.FolderDialogOwner(new IntPtr(123));Check(dialogOwner.Handle==new IntPtr(123),"Explicit native HWND owner preserved without subclassing the widget");
                CustomFallbackImage(dir);
                LocalizedPillSpacing();
                Console.WriteLine("PASS: "+checks+" offline assertions.");return 0;
            } catch(Exception e){Console.Error.WriteLine("FAIL: "+e);return 1;}
        }
    }
}
