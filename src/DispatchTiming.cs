using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;

namespace CodexTray
{
    internal enum DispatchPhase
    {
        Poll, InitialQuota, Eligible, NavigationRequested, WindowDetected, RouteVerified,
        ComposerFirst, ComposerVerified, LayoutReady, DraftProbeDone, DaemonProbe,
        DaemonStart, DaemonLookup, PackageSetup, DaemonReady, SetupQuota, Reserved,
        FinalQuota, FinalDraft, QueueLaunch, NativeSend, TransportReturned, Receipt, Done
    }

    // One bounded, local metadata-only line per eligible send. No prompt, chat ID/title,
    // paths, quota balances, account identifiers or other user content is retained.
    internal sealed class DispatchTiming : IDisposable
    {
        private readonly Stopwatch clock=Stopwatch.StartNew();
        private readonly List<string> stages=new List<string>();
        private bool eligible;
        internal string DiagnosticTarget = "Unknown";
        internal string Outcome = "Incomplete";
        internal void Mark(DispatchPhase phase)
        {
            if(phase==DispatchPhase.Eligible)eligible=true;
            if(stages.Count<48)stages.Add(phase.ToString()+"="+clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture));
        }
        internal static bool SetupQuotaNeedsRefresh(CodexSnapshot snap,long now)
        {
            return snap==null || !snap.QuotaObservedEpoch.HasValue ||
                now<snap.QuotaObservedEpoch.Value || now-snap.QuotaObservedEpoch.Value>15;
        }
        public void Dispose()
        {
            try
            {
                Mark(DispatchPhase.Done);
                DiagnosticExport.Note("DISPATCH_RESULT", "target=" + DiagnosticTarget + " outcome=" + Outcome + " elapsedMs=" + clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture));
            }
            catch {}
            if(!eligible)return;
            try
            {
                var path=Path.Combine(Path.GetDirectoryName(AppConfig.GetConfigPath()),"dispatch-timing.log");
                // This new log contains only enum phase names and elapsed milliseconds.
                if(File.Exists(path)&&new FileInfo(path).Length>65536)File.WriteAllText(path,"");
                File.AppendAllText(path,DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ",CultureInfo.InvariantCulture)+" "+string.Join(" ",stages.ToArray())+Environment.NewLine);
            }
            catch {}
        }
    }
}
