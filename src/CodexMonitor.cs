using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace CodexTray
{
    // NotSubmitted means no queue process was launched; Accepted also needs an actual
    // thread receipt. Once a launch was attempted, a timeout or nonzero exit is uncertain.
    public enum QueueSubmission { NotSubmitted, Accepted, Uncertain }
    public enum RunningStopResult { NotActive, NotBlocked, Suppressed, Requested, Unconfirmed }

    public enum ThreadStateKind
    {
        Idle = 0,
        Working = 1,
        Limit5h = 2,
        LongLimit = 3,
        Completed = 4,
        Aborted = 5,
        OldLimit = 6,
        ReadyAfterLimit = 7
    }

    public sealed class ThreadInfo
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Project { get; set; }
        public string Cwd { get; set; }
        public string FilePath { get; set; }
        public DateTime LastWriteUtc { get; set; }
        public ThreadStateKind State { get; set; }
        public bool InProgress { get; set; }
        public bool HitLimit { get; set; }
        public long? RetryEpoch { get; set; }
        public string LastStartedTs { get; set; }
        public string LastCompleteTs { get; set; }
        public string LastAbortedTs { get; set; }
        public string LastUserMsgTs { get; set; }
        public string ErrorMessage { get; set; }
    }

    public sealed class CodexSnapshot
    {
        public bool HasRateLimits { get; set; }
        public bool HasPrimaryQuota { get; set; }
        public bool HasSecondaryQuota { get; set; }
        // Only a live account/rateLimits/read response may authorize a dispatch.
        public long? QuotaObservedEpoch { get; set; }
        public bool? OrdinaryUsageAllowed { get; set; }
        public bool? SpendControlReached { get; set; }
        public bool? HasCredits { get; set; }
        public bool? UnlimitedCredits { get; set; }
        public decimal? CreditBalance { get; set; }
        public bool WorkspaceSpendBlocked { get; set; }
        public bool OrdinaryPermissionMalformed { get; set; }
        public bool ReportedRateLimitReached { get; set; }
        public double? LivePrimaryUsed { get; set; }
        public double? LiveSecondaryUsed { get; set; }
        public long? LivePrimaryReset { get; set; }
        public long? LiveSecondaryReset { get; set; }
        public long? ObservedResetWindowEpoch { get; set; }
        public long? ObservedResetAtEpoch { get; set; }
        public double Used5hPct { get; set; }
        public long? Reset5hEpoch { get; set; }
        public double UsedWeeklyPct { get; set; }
        public long? ResetWeeklyEpoch { get; set; }
        public bool WeeklyBlocked { get; set; }
        public string PlanType { get; set; }
        public long? EffectiveResetEpoch { get; set; }
        public bool AnySelectedWorking { get; set; }
        public bool AnySelectedLimit5h { get; set; }
        public string ActiveCodexHome { get; set; }
        public List<string> KnownCodexHomes { get; set; }
        public string EmptyReason { get; set; } // "", "no_folder", "no_sessions", "no_limits"
        public List<ThreadInfo> Threads { get; set; }
        // Negative evidence is valid only for a complete fresh scan of the same configured home.
        internal List<string> ConfirmedMissingSelections { get; set; }
        internal string SelectionScanHome { get; set; }
        // Observed local top-level chat tokens, not a division of account quota.
        public List<ChatUsageRow> ChatUsageRows { get; set; }
        public long TotalObservedTokens { get; set; }
        public bool ChatUsagePartial { get; set; }
        public long? ChatUsageStartEpoch { get; set; }
        public long? ChatUsageEndEpoch { get; set; }
        public float[] Remaining5hHistory { get; set; }
        public float[] Used5hHistory { get; set; }
        public DateTime UpdatedUtc { get; set; }

        public CodexSnapshot()
        {
            Threads = new List<ThreadInfo>();
            ConfirmedMissingSelections = new List<string>();
            ChatUsageRows = new List<ChatUsageRow>();
            ChatUsagePartial = true;
            Remaining5hHistory = new float[0];
            Used5hHistory = new float[0];
            UpdatedUtc = DateTime.UtcNow;
        }

        public double Remaining5hPct
        {
            get
            {
                if (!HasRateLimits) return 100.0;
                long now = CodexMonitor.NowEpoch();
                if (Reset5hEpoch.HasValue && now >= Reset5hEpoch.Value) return 100.0;
                double r = 100.0 - Used5hPct;
                return r < 0 ? 0 : (r > 100 ? 100 : r);
            }
        }

        public double RemainingWeeklyPct
        {
            get
            {
                if (!HasRateLimits) return 100.0;
                double r = 100.0 - UsedWeeklyPct;
                return r < 0 ? 0 : (r > 100 ? 100 : r);
            }
        }
    }

    public sealed class CodexMonitor
    {
        private sealed class RolloutCacheEntry
        {
            public long Offset;
            public string LastStartedTs;
            public string LastCompleteTs;
            public string LastCompleteErrMsg;
            public string LastCompleteErrCode;
            // Retry identity belongs to this completion, not the newest quota read later.
            public long? LastCompleteRetryEpoch;
            public DateTime? ExactQuotaTs;
            public double? ExactPrimaryUsed, ExactSecondaryUsed;
            public long? ExactPrimaryReset, ExactSecondaryReset;
            public string LastAbortedTs;
            public string LastUserMsgTs;
            public string FirstUserText;
            public double? Used5h;
            public long? Reset5h;
            public double? Used7d;
            public long? Reset7d;
            public string PlanType;
            public DateTime? LastRlTs;
            public long? LastCumulativeTokens;
            public long? LastTokenEventEpoch;
            public List<ChatUsageSample> Usage = new List<ChatUsageSample>();
            public Dictionary<string, long> SeenTokenEvents = new Dictionary<string, long>(StringComparer.Ordinal);
        }

        private sealed class MetaCacheEntry
        {
            public string Id;
            public string Cwd;
            public bool IsInteractive;
            public bool IsSubagent;
            public bool IsNoninteractive;
        }

        private readonly string _defaultCodexHome;
        private readonly object _pollLock = new object();
        private readonly Dictionary<string, RolloutCacheEntry> _rolloutCache = new Dictionary<string, RolloutCacheEntry>();
        private readonly Dictionary<string, MetaCacheEntry> _metaCache = new Dictionary<string, MetaCacheEntry>();
        private readonly List<float> _remHistory = new List<float>();
        private readonly List<float> _usedHistory = new List<float>();
        private readonly JavaScriptSerializer _ser = new JavaScriptSerializer();
        private DateTime _lastListScanUtc = DateTime.MinValue;
        private string _lastIndexSig = "";
        private string _lastConfiguredHome = null;
        private List<string> _cachedHomes = new List<string>();
        private bool _anySessionsDirFound;
        private List<FileInfo> _cachedFiles = new List<FileInfo>();
        private List<FileInfo> _cachedInventory = new List<FileInfo>();
        private List<FileInfo> _cachedVisibleFiles = new List<FileInfo>();
        private string _cachedVisibleSelectionKey;
        private Dictionary<string, string> _cachedNames = new Dictionary<string, string>();
        private readonly byte[] _readBuf = new byte[32768];
        private readonly MemoryStream _lineBuf = new MemoryStream(1024);
        private int _historyCap = 60;
        private double _lastRecordedUsed = -1;
        private DateTime _lastHistoryPushUtc = DateTime.MinValue;

        public CodexMonitor()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            _defaultCodexHome = Path.Combine(home, ".codex");
            _ser.MaxJsonLength = 8 * 1024 * 1024;
        }

        public static string NormalizeCodexHome(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            try
            {
                string p = Path.GetFullPath(path.Trim().Trim('"')).TrimEnd('\\', '/');
                string leaf = Path.GetFileName(p);
                if (string.Equals(leaf, "sessions", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(leaf, "archived_sessions", StringComparison.OrdinalIgnoreCase))
                {
                    string parent = Path.GetDirectoryName(p);
                    if (!string.IsNullOrEmpty(parent)) return parent;
                }
                if (!HasCodexLayout(p))
                {
                    string[] nested = {
                        Path.Combine(p, ".codex"),
                        Path.Combine(p, "home"),
                        Path.Combine(p, "home", ".codex")
                    };
                    for (int i = 0; i < nested.Length; i++)
                    {
                        if (HasCodexLayout(nested[i])) return nested[i];
                    }
                }
                return p;
            }
            catch { return path.Trim().Trim('"'); }
        }

        // A manually selected directory must resolve to an actual Codex layout.
        // Cancel or an unrelated directory must never replace a working setting.
        internal static bool TryNormalizeSelectedCodexHome(string path,out string normalized)
        {
            normalized = NormalizeCodexHome(path);
            if (!HasCodexLayout(normalized)) { normalized = ""; return false; }
            return true;
        }

        private static bool HasCodexLayout(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            return Directory.Exists(Path.Combine(dir, "sessions")) ||
                   Directory.Exists(Path.Combine(dir, "archived_sessions")) ||
                   File.Exists(Path.Combine(dir, "session_index.jsonl"));
        }

        private static bool HasAnySessionFile(string dir)
        {
            try
            {
                string sDir = Path.Combine(dir, "sessions");
                if (Directory.Exists(sDir))
                {
                    foreach (string f in Directory.EnumerateFiles(sDir, "*.jsonl", SearchOption.AllDirectories))
                        return true;
                }
                string aDir = Path.Combine(dir, "archived_sessions");
                if (Directory.Exists(aDir))
                {
                    foreach (string f in Directory.EnumerateFiles(aDir, "*.jsonl", SearchOption.AllDirectories))
                        return true;
                }
            }
            catch { }
            return false;
        }

        private static void AddUniqueDir(List<string> list, HashSet<string> seen, string raw)
        {
            string norm = NormalizeCodexHome(raw);
            if (string.IsNullOrEmpty(norm) || !Directory.Exists(norm)) return;
            if (seen.Add(norm)) list.Add(norm);
        }

        private List<string> ResolveCodexHomes(AppConfig cfg, out bool anySessionsDir)
        {
            List<string> candidates = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. User-selected folder (highest priority & exclusive when valid so stale default logs never mix in)
            if (cfg != null && !string.IsNullOrWhiteSpace(cfg.CodexHomePath))
            {
                AddUniqueDir(candidates, seen, cfg.CodexHomePath);
                if (candidates.Count > 0)
                {
                    anySessionsDir = false;
                    for (int i = 0; i < candidates.Count; i++)
                    {
                        if (Directory.Exists(Path.Combine(candidates[i], "sessions")) ||
                            Directory.Exists(Path.Combine(candidates[i], "archived_sessions")))
                            anySessionsDir = true;
                    }
                    return candidates;
                }
            }

            // 2. CODEX_HOME environment variable (Process / User / Machine)
            AddUniqueDir(candidates, seen, Environment.GetEnvironmentVariable("CODEX_HOME", EnvironmentVariableTarget.Process));
            AddUniqueDir(candidates, seen, Environment.GetEnvironmentVariable("CODEX_HOME", EnvironmentVariableTarget.User));
            AddUniqueDir(candidates, seen, Environment.GetEnvironmentVariable("CODEX_HOME", EnvironmentVariableTarget.Machine));

            // 3. Default %USERPROFILE%\.codex
            AddUniqueDir(candidates, seen, _defaultCodexHome);

            // Fast path: if any primary location already has session logs, use it without scanning other drives
            bool hasLogs = false;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (HasAnySessionFile(candidates[i])) { hasLogs = true; break; }
            }

            // 4. Auto-discover moved Codex folders on other fixed drives (e.g., E:\.codex, E:\Dev\.codex, E:\Users\Name\.codex)
            if (!hasLogs)
            {
                try
                {
                    DriveInfo[] drives = DriveInfo.GetDrives();
                    for (int d = 0; d < drives.Length; d++)
                    {
                        DriveInfo di = drives[d];
                        if (!di.IsReady || di.DriveType != DriveType.Fixed) continue;
                        string root = di.RootDirectory.FullName;

                        string[] direct = {
                            Path.Combine(root, ".codex"),
                            Path.Combine(root, "codex"),
                            Path.Combine(root, "codex", "home"),
                            Path.Combine(root, "codex", "home", ".codex"),
                            Path.Combine(root, "codex", ".codex"),
                            Path.Combine(root, "CodexHome")
                        };
                        for (int k = 0; k < direct.Length; k++)
                        {
                            if (HasCodexLayout(direct[k])) AddUniqueDir(candidates, seen, direct[k]);
                        }

                        // 1-level shallow scan (e.g., E:\AI\.codex, E:\Work\codex) + E:\Users\*\.codex
                        try
                        {
                            string[] topDirs = Directory.GetDirectories(root);
                            for (int t = 0; t < topDirs.Length; t++)
                            {
                                string td = topDirs[t];
                                string name = Path.GetFileName(td);
                                if (string.IsNullOrEmpty(name)) continue;
                                if (string.Equals(name, "$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(name, "System Volume Information", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(name, "Windows", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(name, "Program Files", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(name, "Program Files (x86)", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(name, "ProgramData", StringComparison.OrdinalIgnoreCase))
                                    continue;

                                string dot = Path.Combine(td, ".codex");
                                if (HasCodexLayout(dot)) AddUniqueDir(candidates, seen, dot);

                                string subCodex = Path.Combine(td, "codex");
                                if (HasCodexLayout(subCodex)) AddUniqueDir(candidates, seen, subCodex);

                                string subHome = Path.Combine(td, "home");
                                if (HasCodexLayout(subHome)) AddUniqueDir(candidates, seen, subHome);

                                string subHomeDot = Path.Combine(subHome, ".codex");
                                if (HasCodexLayout(subHomeDot)) AddUniqueDir(candidates, seen, subHomeDot);

                                if (string.Equals(name, "Users", StringComparison.OrdinalIgnoreCase))
                                {
                                    try
                                    {
                                        string[] users = Directory.GetDirectories(td);
                                        for (int u = 0; u < users.Length; u++)
                                        {
                                            string uDot = Path.Combine(users[u], ".codex");
                                            if (HasCodexLayout(uDot)) AddUniqueDir(candidates, seen, uDot);
                                        }
                                    }
                                    catch { }
                                }
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }

            anySessionsDir = false;
            List<string> active = new List<string>();
            for (int i = 0; i < candidates.Count; i++)
            {
                string c = candidates[i];
                if (Directory.Exists(Path.Combine(c, "sessions")) || Directory.Exists(Path.Combine(c, "archived_sessions")))
                {
                    anySessionsDir = true;
                    active.Add(c);
                }
                else if (File.Exists(Path.Combine(c, "session_index.jsonl")))
                {
                    active.Add(c);
                }
            }
            return active;
        }

        public static long NowEpoch()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        public static DateTime EpochToLocal(long epoch)
        {
            DateTime utc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(epoch);
            return utc.ToLocalTime();
        }

        public void SetHistoryCapacity(int cap)
        {
            _historyCap = Math.Max(20, Math.Min(180, cap));
        }

        public CodexSnapshot Poll(AppConfig cfg, bool forceRescanFiles)
        {
            lock (_pollLock)
            {
                return PollLocked(cfg, forceRescanFiles);
            }
        }

        private CodexSnapshot PollLocked(AppConfig cfg, bool forceRescanFiles)
        {
            CodexSnapshot snap = new CodexSnapshot();
            long now = NowEpoch();

            // Age out the observed history even for rollouts that are no longer in the recent list.
            foreach (RolloutCacheEntry cached in _rolloutCache.Values) PruneTokenUsage(cached, now);

            string cfgHome = (cfg != null && cfg.CodexHomePath != null) ? cfg.CodexHomePath.Trim() : "";
            double rescanSec = _cachedFiles.Count == 0 ? 15.0 : 30.0;
            if (forceRescanFiles || _lastConfiguredHome != cfgHome ||
                (DateTime.UtcNow - _lastListScanUtc).TotalSeconds >= rescanSec)
            {
                _lastListScanUtc = DateTime.UtcNow;
                _lastConfiguredHome = cfgHome;
                _cachedHomes = ResolveCodexHomes(cfg, out _anySessionsDirFound);
                RefreshSessionNamesIfChanged(_cachedHomes);
                HashSet<string> allRolloutIds;
                bool completeInventory;
                // Inventory is uncapped. The original 60-file telemetry lane stays independent
                // of the UI recipient list; background CLI/agent activity cannot crowd out chats.
                _cachedInventory = FindRecentRollouts(_cachedHomes, int.MaxValue, out allRolloutIds, out completeInventory);
                _cachedFiles = _cachedInventory.GetRange(0, Math.Min(60, _cachedInventory.Count));
                _cachedVisibleSelectionKey = null;
                // The recent list has a display cap; only the full scan plus successful read-only
                // state DB lookups can prove a selection is gone. Never prune on a partial poll.
                string normalized = string.IsNullOrEmpty(cfgHome) ? null : NormalizeCodexHome(cfgHome);
                bool configuredHomeValid = string.IsNullOrEmpty(cfgHome) ||
                    (_cachedHomes.Count == 1 && string.Equals(normalized, _cachedHomes[0], StringComparison.OrdinalIgnoreCase));
                if (configuredHomeValid)
                {
                    snap.SelectionScanHome = cfgHome;
                    var selectedIds = cfg == null || cfg.SelectedThreadIds == null ? new string[0] : cfg.SelectedThreadIds.ToArray();
                    snap.ConfirmedMissingSelections = FindConfirmedMissingSelections(selectedIds, _cachedHomes, allRolloutIds, completeInventory);
                }
            }

            snap.KnownCodexHomes = new List<string>(_cachedHomes);
            if (_cachedHomes.Count > 0)
                snap.ActiveCodexHome = _cachedHomes[0];

            if (_cachedFiles.Count == 0)
            {
                snap.EmptyReason = _anySessionsDirFound ? "no_sessions" : "no_folder";
                return snap;
            }

            DateTime? freshestRlTs = null;
            double? freshUsed5 = null;
            long? freshReset5 = null;
            double? freshUsed7 = null;
            long? freshReset7 = null;
            string freshPlan = null;
            var usageSamples = new List<ChatUsageSample>();
            var usageThreads = new List<ThreadInfo>();
            var usageSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var legacyVisibleSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var selectedIdsForView = new HashSet<string>(cfg.SelectedThreadIds ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            var selectedKey = string.Join("|", (cfg.SelectedThreadIds ?? new List<string>()).ToArray());
            if (_cachedVisibleSelectionKey != selectedKey)
            {
                _cachedVisibleFiles = SelectVisibleRollouts(_cachedInventory, selectedIdsForView, 20, _cachedNames);
                _cachedVisibleSelectionKey = selectedKey;
            }
            var visiblePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (FileInfo f in _cachedVisibleFiles) visiblePaths.Add(f.FullName);
            var pollFiles = new List<FileInfo>(_cachedFiles);
            var included = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (FileInfo f in _cachedFiles) included.Add(f.FullName);
            foreach (FileInfo f in _cachedVisibleFiles) if (included.Add(f.FullName)) pollFiles.Add(f);

            for (int i = 0; i < pollFiles.Count; i++)
            {
                FileInfo fi = pollFiles[i];
                string path = fi.FullName;
                bool visible = visiblePaths.Contains(path);
                // Preserve the old telemetry cap, age cutoff and sampling order.
                bool telemetry = i < _cachedFiles.Count &&
                    !(legacyVisibleSeen.Count >= 20 && fi.LastWriteTimeUtc < DateTime.UtcNow.AddHours(-30));
                if (!visible && !telemetry) continue;
                MetaCacheEntry meta = GetMeta(path);
                bool needRl = telemetry && i < 12;
                if (meta.IsSubagent && !needRl) continue;
                RolloutCacheEntry entry = UpdateRolloutCache(path, needRl || i < 25, fi.LastWriteTimeUtc);

                if (telemetry && entry.LastRlTs.HasValue && (entry.Used5h.HasValue || entry.Used7d.HasValue))
                {
                    if (!freshestRlTs.HasValue || entry.LastRlTs.Value > freshestRlTs.Value)
                    {
                        freshestRlTs = entry.LastRlTs;
                        freshUsed5 = entry.Used5h;
                        freshReset5 = entry.Reset5h;
                        freshUsed7 = entry.Used7d;
                        freshReset7 = entry.Reset7d;
                        freshPlan = entry.PlanType;
                    }
                }

                if (meta.IsSubagent) continue;

                string tid = meta.Id;
                if (string.IsNullOrEmpty(tid))
                {
                    Match m = Regex.Match(fi.Name, @"([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})");
                    if (m.Success) tid = m.Groups[1].Value;
                    else continue;
                }

                string title;
                if (!_cachedNames.TryGetValue(tid, out title) || string.IsNullOrWhiteSpace(title))
                {
                    if (!string.IsNullOrWhiteSpace(entry.FirstUserText))
                        title = entry.FirstUserText;
                    else if (!string.IsNullOrEmpty(meta.Cwd))
                        title = Path.GetFileName(meta.Cwd.TrimEnd('\\', '/')) + " · " + fi.LastWriteTimeUtc.ToLocalTime().ToString("dd.MM");
                    else
                        title = "Chat " + tid.Substring(0, Math.Min(6, tid.Length));
                }
                if (title == "Guardian review") continue;

                DateTime? startedDt = ParseIsoUtc(entry.LastStartedTs);
                DateTime? completeDt = ParseIsoUtc(entry.LastCompleteTs);
                DateTime? abortedDt = ParseIsoUtc(entry.LastAbortedTs);
                DateTime? endedDt = completeDt;
                if (abortedDt.HasValue && (!endedDt.HasValue || abortedDt.Value > endedDt.Value))
                    endedDt = abortedDt;

                bool inProgress = startedDt.HasValue && (!endedDt.HasValue || startedDt.Value > endedDt.Value);
                bool endedByComplete = !inProgress && completeDt.HasValue && endedDt.HasValue && completeDt.Value == endedDt.Value;
                bool hitLimit = endedByComplete && IsUsageLimitError(entry.LastCompleteErrCode, entry.LastCompleteErrMsg);
                long? retryEpoch = hitLimit ? entry.LastCompleteRetryEpoch : null;

                ThreadInfo ti = new ThreadInfo();
                ti.Id = tid;
                ti.Title = title;
                ti.Cwd = meta.Cwd ?? "";
                ti.Project = string.IsNullOrEmpty(ti.Cwd) ? "" : Path.GetFileName(ti.Cwd.TrimEnd('\\', '/'));
                ti.FilePath = path;
                ti.LastWriteUtc = fi.LastWriteTimeUtc;
                ti.InProgress = inProgress;
                ti.HitLimit = hitLimit;
                ti.RetryEpoch = retryEpoch;
                ti.LastStartedTs = entry.LastStartedTs;
                ti.LastCompleteTs = entry.LastCompleteTs;
                ti.LastAbortedTs = entry.LastAbortedTs;
                ti.LastUserMsgTs = entry.LastUserMsgTs;
                ti.ErrorMessage = entry.LastCompleteErrMsg;

                if (telemetry && meta.IsInteractive && legacyVisibleSeen.Count < 20) legacyVisibleSeen.Add(ti.Id);
                if (visible && meta.IsInteractive) snap.Threads.Add(ti);
                if (telemetry && usageSeen.Add(ti.Id))
                {
                    string usageTitle;
                    if (!_cachedNames.TryGetValue(ti.Id, out usageTitle) || string.IsNullOrWhiteSpace(usageTitle))
                        usageTitle = (string.IsNullOrEmpty(ti.Project) ? "Chat" : ti.Project) + " · " + ti.Id.Substring(0, Math.Min(8, ti.Id.Length));
                    if (meta.IsNoninteractive) usageTitle = "CLI · " + usageTitle;
                    usageThreads.Add(new ThreadInfo { Id = ti.Id, Title = usageTitle, Project = ti.Project });
                    foreach (ChatUsageSample sample in entry.Usage)
                    {
                        sample.ThreadId = ti.Id;
                        usageSamples.Add(sample);
                    }
                }
            }

            var titleCounts = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            foreach (ThreadInfo ti in snap.Threads)
            {
                int count;
                titleCounts.TryGetValue(ti.Title ?? "", out count);
                titleCounts[ti.Title ?? ""] = count + 1;
            }
            foreach (ThreadInfo ti in snap.Threads)
            {
                if (titleCounts[ti.Title ?? ""] > 1)
                    ti.Title += " · " + ti.Id.Substring(0, Math.Min(8, ti.Id.Length));
            }

            if (freshUsed5.HasValue || freshUsed7.HasValue)
            {
                snap.HasRateLimits = true;
                snap.HasPrimaryQuota = freshUsed5.HasValue;
                snap.HasSecondaryQuota = freshUsed7.HasValue;
                snap.Used5hPct = freshUsed5.HasValue ? freshUsed5.Value : 0;
                snap.Reset5hEpoch = freshReset5;
                snap.UsedWeeklyPct = freshUsed7.HasValue ? freshUsed7.Value : 0;
                snap.ResetWeeklyEpoch = freshReset7;
                snap.PlanType = freshPlan;
                snap.WeeklyBlocked = freshUsed7.HasValue && freshUsed7.Value >= 99.9 &&
                                     (!freshReset7.HasValue || freshReset7.Value > now);
            }

            List<string> selSnap = cfg.SelectedThreadIds != null ? new List<string>(cfg.SelectedThreadIds) : new List<string>();
            HashSet<string> selected = new HashSet<string>(selSnap);
            long? selLimitReset = null;
            bool freshLimit5hHit = false;

            // Live account windows are authoritative for display and eligibility; stale transcript
            // percentages must not replace a freshly observed server reset.
            if (!string.IsNullOrEmpty(snap.ActiveCodexHome))
            {
                bool watchRunning = cfg.AutoEnabled && !cfg.AllowCredits && snap.Threads.Exists(delegate(ThreadInfo t) { return t.InProgress && selected.Contains(t.Id); });
                ReadCachedSpendPermission(snap,now,watchRunning);
            }

            for (int i = 0; i < snap.Threads.Count; i++)
            {
                ThreadInfo ti = snap.Threads[i];
                long? eff = ComputeEffectiveReset(ti, snap);
                bool matchesCurrentWindow = eff.HasValue && (
                    (snap.Reset5hEpoch.HasValue && Math.Abs(eff.Value - snap.Reset5hEpoch.Value) <= 600) ||
                    (snap.ResetWeeklyEpoch.HasValue && Math.Abs(eff.Value - snap.ResetWeeklyEpoch.Value) <= 3600));
                DateTime? compUtc = ParseIsoUtc(ti.LastCompleteTs);
                bool staleLimit = ti.HitLimit && !matchesCurrentWindow &&
                                  compUtc.HasValue && (DateTime.UtcNow - compUtc.Value).TotalHours >= 10.0;
                bool isLong = snap.WeeklyBlocked || (ti.HitLimit && !staleLimit && eff.HasValue && (eff.Value - now) > 6 * 3600);
                bool recovered = HasRecoveredLimit(ti,snap,NowEpoch());

                if (ti.InProgress) ti.State = ThreadStateKind.Working;
                else if (recovered && (!staleLimit || (ti.RetryEpoch.HasValue &&
                    ((ti.RetryEpoch.Value <= now && now - ti.RetryEpoch.Value <= 6 * 3600) ||
                    (snap.ObservedResetWindowEpoch.HasValue && Math.Abs((double)ti.RetryEpoch.Value - snap.ObservedResetWindowEpoch.Value) <= 600)))))
                    ti.State = ThreadStateKind.ReadyAfterLimit;
                else if (staleLimit) ti.State = ThreadStateKind.OldLimit;
                else if (isLong) ti.State = ThreadStateKind.LongLimit;
                else if (ti.HitLimit) ti.State = ThreadStateKind.Limit5h;
                else if (!string.IsNullOrEmpty(ti.LastCompleteTs) && (string.IsNullOrEmpty(ti.LastAbortedTs) || string.CompareOrdinal(ti.LastCompleteTs, ti.LastAbortedTs) >= 0))
                    ti.State = ThreadStateKind.Completed;
                else if (!string.IsNullOrEmpty(ti.LastAbortedTs)) ti.State = ThreadStateKind.Aborted;
                else ti.State = ThreadStateKind.Idle;

                // Codex sometimes stops at 99% used_percent and emits usage_limit_exceeded without a final 100% rate_limits event.
                if (legacyVisibleSeen.Contains(ti.Id) && ti.State == ThreadStateKind.Limit5h && compUtc.HasValue &&
                    (!freshestRlTs.HasValue || compUtc.Value >= freshestRlTs.Value.AddSeconds(-2)) &&
                    snap.Reset5hEpoch.HasValue && now < snap.Reset5hEpoch.Value)
                {
                    freshLimit5hHit = true;
                }

                if (selected.Contains(ti.Id))
                {
                    if (ti.State == ThreadStateKind.Working) snap.AnySelectedWorking = true;
                    if (ti.State == ThreadStateKind.Limit5h)
                    {
                        snap.AnySelectedLimit5h = true;
                        if (eff.HasValue && (!selLimitReset.HasValue || eff.Value < selLimitReset.Value))
                            selLimitReset = eff;
                    }
                }
            }

            if (freshLimit5hHit && !snap.LivePrimaryUsed.HasValue && snap.HasRateLimits && snap.Used5hPct < 100.0)
                snap.Used5hPct = 100.0;

            if (snap.HasRateLimits)
            {
                // Push history point after final 0% snapping so chart & pill match Codex Desktop exactly
                if ((DateTime.UtcNow - _lastHistoryPushUtc).TotalSeconds >= 20.0 ||
                    Math.Abs(snap.Used5hPct - _lastRecordedUsed) >= 0.5 ||
                    _remHistory.Count == 0)
                {
                    _lastHistoryPushUtc = DateTime.UtcNow;
                    _lastRecordedUsed = snap.Used5hPct;
                    _remHistory.Add((float)snap.Remaining5hPct);
                    _usedHistory.Add((float)snap.Used5hPct);
                    while (_remHistory.Count > _historyCap) _remHistory.RemoveAt(0);
                    while (_usedHistory.Count > _historyCap) _usedHistory.RemoveAt(0);
                }
            }

            // Local calendar day, independent of the server's quota windows. Offset transitions
            // are resolved independently for each midnight instead of assuming a 24-hour day.
            long usageStart, usageEnd;
            GetLocalDayUsageWindow(now,TimeZoneInfo.Local,out usageStart,out usageEnd);
            snap.ChatUsageStartEpoch = usageStart;
            snap.ChatUsageEndEpoch = usageEnd;
            snap.ChatUsageRows = ChatUsage.Calculate(usageSamples, usageStart, usageEnd, usageThreads);
            foreach (ChatUsageRow row in snap.ChatUsageRows)
            {
                if (row.Tokens > long.MaxValue - snap.TotalObservedTokens) { snap.TotalObservedTokens = long.MaxValue; break; }
                snap.TotalObservedTokens += row.Tokens;
            }

            snap.Remaining5hHistory = _remHistory.ToArray();
            snap.Used5hHistory = _usedHistory.ToArray();

            snap.EffectiveResetEpoch = selLimitReset.HasValue ? selLimitReset : snap.Reset5hEpoch;
            if (!snap.HasRateLimits)
                snap.EmptyReason = _cachedFiles.Count == 0 ? (_anySessionsDirFound ? "no_sessions" : "no_folder") : "no_limits";
            // Refresh independently from transcript windows. A timer passing or a
            // percentage falling isn't proof that included usage has been restored.
            return snap;
        }

        public static long? ComputeEffectiveReset(ThreadInfo ti, CodexSnapshot snap)
        {
            long? reset5 = snap != null ? snap.Reset5hEpoch : null;
            long? retry = ti != null ? ti.RetryEpoch : null;
            if (reset5.HasValue && retry.HasValue)
                return Math.Abs(reset5.Value - retry.Value) <= 120 ? reset5.Value : retry.Value;
            if (retry.HasValue) return retry.Value;
            if (reset5.HasValue) return reset5.Value;
            return null;
        }

        // Historical error information survives recovery for the auto scheduler. The UI can
        // display readiness from verified current quota and an actually elapsed old retry time,
        // including after Tray restarts when no in-memory observed-reset event is available.
        internal static bool HasRecoveredLimit(ThreadInfo ti, CodexSnapshot snap, long now)
        {
            if (ti == null || snap == null || !ti.HitLimit || ti.InProgress || snap.WeeklyBlocked ||
                !CanAttemptWithoutCredits(snap,now)) return false;
            if (ti.RetryEpoch.HasValue && ti.RetryEpoch.Value > 0 && ti.RetryEpoch.Value <= now) return true;
            if (!snap.ObservedResetWindowEpoch.HasValue || !snap.ObservedResetAtEpoch.HasValue || snap.ObservedResetAtEpoch.Value > now ||
                now - snap.ObservedResetAtEpoch.Value > 6 * 3600) return false;
            if (ti.RetryEpoch.HasValue && Math.Abs((double)ti.RetryEpoch.Value - snap.ObservedResetWindowEpoch.Value) <= 600) return true;
            DateTime? ended = ParseIsoUtc(ti.LastCompleteTs);
            return ended.HasValue && (long)(ended.Value - new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds <= snap.ObservedResetAtEpoch.Value;
        }

        public ThreadInfo RefreshSingleThread(ThreadInfo ti)
        {
            lock (_pollLock)
            {
                if (ti == null || string.IsNullOrEmpty(ti.FilePath)) return ti;
                RolloutCacheEntry entry = UpdateRolloutCache(ti.FilePath, true, File.GetLastWriteTimeUtc(ti.FilePath));
                DateTime? startedDt = ParseIsoUtc(entry.LastStartedTs);
                DateTime? completeDt = ParseIsoUtc(entry.LastCompleteTs);
                DateTime? abortedDt = ParseIsoUtc(entry.LastAbortedTs);
                DateTime? endedDt = completeDt;
                if (abortedDt.HasValue && (!endedDt.HasValue || abortedDt.Value > endedDt.Value))
                    endedDt = abortedDt;

                ThreadInfo copy = new ThreadInfo();
                copy.Id = ti.Id;
                copy.Title = ti.Title;
                copy.Cwd = ti.Cwd;
                copy.Project = ti.Project;
                copy.FilePath = ti.FilePath;
                copy.LastStartedTs = entry.LastStartedTs;
                copy.LastCompleteTs = entry.LastCompleteTs;
                copy.LastAbortedTs = entry.LastAbortedTs;
                copy.LastUserMsgTs = entry.LastUserMsgTs;
                copy.InProgress = startedDt.HasValue && (!endedDt.HasValue || startedDt.Value > endedDt.Value);
                return copy;
            }
        }

        internal static List<string> FindConfirmedMissingSelections(IEnumerable<string> selected, IList<string> homes,
            HashSet<string> allRolloutIds, bool completeInventory)
        {
            var absent = new List<string>();
            if (!completeInventory || homes == null || homes.Count == 0 || allRolloutIds == null || selected == null) return absent;
            var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in selected)
            {
                Guid parsed;
                if (Guid.TryParseExact(id, "D", out parsed) && !allRolloutIds.Contains(id)) candidates.Add(id);
            }
            if (candidates.Count == 0) return absent;
            try
            {
                foreach (string home in homes)
                {
                    // A missing/locked/obsolete DB or schema is unknown, not deletion.
                    using (var db = new DraftTransport.ReadDatabase(Path.Combine(home, "state_5.sqlite")))
                    {
                        foreach (string id in new List<string>(candidates))
                            if (db.Query("SELECT id FROM threads WHERE id=?1 COLLATE NOCASE LIMIT 2", id) != null)
                                candidates.Remove(id);
                    }
                    if (candidates.Count == 0) return absent;
                }
                absent.AddRange(candidates);
            }
            catch { }
            return absent;
        }

        internal static List<FileInfo> FindRecentRollouts(List<string> homes, int limit, out HashSet<string> allRolloutIds, out bool completeInventory)
        {
            allRolloutIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            completeInventory = homes != null && homes.Count > 0;
            List<FileInfo> list = new List<FileInfo>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (homes == null) return list;
            for (int h = 0; h < homes.Count; h++)
            {
                string[] subDirs = {
                    Path.Combine(homes[h], "sessions"),
                    Path.Combine(homes[h], "archived_sessions")
                };
                // Enumerate the home once so a failed access cannot masquerade as an empty folder.
                HashSet<string> presentDirs;
                try { presentDirs = new HashSet<string>(Directory.GetDirectories(homes[h]), StringComparer.OrdinalIgnoreCase); }
                catch { completeInventory = false; continue; }
                if (!presentDirs.Contains(subDirs[0]) && !presentDirs.Contains(subDirs[1])) completeInventory = false;
                for (int s = 0; s < subDirs.Length; s++)
                {
                    if (!presentDirs.Contains(subDirs[s])) continue;
                    try
                    {
                        string[] files = Directory.GetFiles(subDirs[s], "*.jsonl", SearchOption.AllDirectories);
                        for (int i = 0; i < files.Length; i++)
                        {
                            string fp = files[i];
                            if (string.Equals(Path.GetFileName(fp), "session_index.jsonl", StringComparison.OrdinalIgnoreCase))
                                continue;
                            if (!seen.Add(fp)) continue;
                            // Canonical rollout filenames embed the UUID. Unknown filenames are
                            // conservatively not proof of absence (some installs use other layouts).
                            Match id = Regex.Match(Path.GetFileName(fp), @"([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\.jsonl$", RegexOptions.IgnoreCase);
                            if (id.Success) allRolloutIds.Add(id.Groups[1].Value);
                            else completeInventory = false;
                            try { list.Add(new FileInfo(fp)); } catch { completeInventory = false; }
                        }
                    }
                    catch { completeInventory = false; }
                }
            }
            list.Sort(delegate(FileInfo a, FileInfo b) { return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc); });
            if (list.Count > limit) list.RemoveRange(limit, list.Count - limit);
            return list;
        }

        internal List<FileInfo> SelectVisibleRollouts(List<FileInfo> inventory, HashSet<string> selected, int limit,
            Dictionary<string, string> names)
        {
            var result = new List<FileInfo>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new HashSet<string>(selected ?? new HashSet<string>(), StringComparer.OrdinalIgnoreCase);
            int recent = 0;
            foreach (FileInfo file in inventory)
            {
                if (recent >= limit && pending.Count == 0) break;
                MetaCacheEntry meta = GetMeta(file.FullName);
                if (!meta.IsInteractive || !seen.Add(meta.Id)) continue;
                string title;
                if (names != null && names.TryGetValue(meta.Id, out title) && title == "Guardian review") continue;
                bool isSelected = pending.Remove(meta.Id);
                if (recent < limit)
                {
                    result.Add(file);
                    recent++;
                }
                else if (isSelected) result.Add(file);
            }
            return result;
        }

        private void RefreshSessionNamesIfChanged(List<string> homes)
        {
            StringBuilder sig = new StringBuilder();
            if (homes != null)
            {
                for (int h = 0; h < homes.Count; h++)
                {
                    string ip = Path.Combine(homes[h], "session_index.jsonl");
                    sig.Append(ip).Append('|');
                    if (File.Exists(ip))
                    {
                        try
                        {
                            FileInfo fi = new FileInfo(ip);
                            sig.Append(fi.LastWriteTimeUtc.Ticks).Append(':').Append(fi.Length);
                        }
                        catch { }
                    }
                    sig.Append(';');
                }
            }
            string s = sig.ToString();
            if (s == _lastIndexSig) return;
            _lastIndexSig = s;
            _cachedNames = ReadSessionNames(homes);
        }

        private Dictionary<string, string> ReadSessionNames(List<string> homes)
        {
            Dictionary<string, string> names = new Dictionary<string, string>();
            if (homes == null) return names;
            for (int h = 0; h < homes.Count; h++)
            {
                string indexPath = Path.Combine(homes[h], "session_index.jsonl");
                if (!File.Exists(indexPath)) continue;
                try
                {
                    string[] lines = File.ReadAllLines(indexPath, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i];
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        try
                        {
                            Dictionary<string, object> obj = _ser.Deserialize<Dictionary<string, object>>(line);
                            if (obj == null) continue;
                            if (obj.ContainsKey("id") && obj.ContainsKey("thread_name"))
                            {
                                string id = Convert.ToString(obj["id"]);
                                string nm = Convert.ToString(obj["thread_name"]);
                                if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(nm))
                                    names[id] = nm;
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return names;
        }

        private MetaCacheEntry GetMeta(string path)
        {
            MetaCacheEntry entry;
            if (_metaCache.TryGetValue(path, out entry)) return entry;

            entry = new MetaCacheEntry();
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                {
                    string first = sr.ReadLine();
                    if (!string.IsNullOrEmpty(first))
                    {
                        Dictionary<string, object> obj = _ser.Deserialize<Dictionary<string, object>>(first);
                        if (string.Equals(Val(obj, "type") as string, "session_meta", StringComparison.Ordinal))
                        {
                            Dictionary<string, object> pl = obj["payload"] as Dictionary<string, object>;
                            if (pl != null)
                            {
                                if (pl.ContainsKey("id") && pl["id"] != null)
                                    entry.Id = Convert.ToString(pl["id"]);
                                if (pl.ContainsKey("cwd") && pl["cwd"] != null)
                                    entry.Cwd = Convert.ToString(pl["cwd"]);
                                string source = Val(pl, "source") as string;
                                entry.IsNoninteractive = string.Equals(source, "exec", StringComparison.OrdinalIgnoreCase);
                                if (pl.ContainsKey("source") && pl["source"] is Dictionary<string, object>)
                                {
                                    Dictionary<string, object> src = (Dictionary<string, object>)pl["source"];
                                    if (src.ContainsKey("subagent")) entry.IsSubagent = true;
                                }
                                // An explicit session id and recognized interactive source are required.
                                // A UUID inferred from a filename supports statistics, not automatic sending.
                                Guid id;
                                entry.IsInteractive = Guid.TryParse(entry.Id, out id) && IsInteractiveSource(source);
                            }
                        }
                    }
                }
            }
            catch { }

            // An empty/partially written/unrecognized header must be retried on later scans.
            // Otherwise a rollout first seen while being created could be misclassified forever.
            Guid metaId;
            if (Guid.TryParse(entry.Id, out metaId) && (entry.IsInteractive || entry.IsSubagent || entry.IsNoninteractive))
                _metaCache[path] = entry;
            return entry;
        }

        private static bool IsInteractiveSource(string source)
        {
            switch ((source ?? "").ToLowerInvariant())
            {
                case "cli": case "vscode": case "desktop": case "app-server":
                case "app_server": case "appserver": case "work":
                    return true;
                default:
                    return false;
            }
        }

        private static bool ContainsBytes(byte[] hay, int start, int len, byte[] needle)
        {
            int nLen = needle.Length;
            if (nLen == 0 || len < nLen) return false;
            int end = start + len - nLen;
            byte first = needle[0];
            for (int i = start; i <= end; i++)
            {
                if (hay[i] != first) continue;
                bool match = true;
                for (int j = 1; j < nLen; j++)
                {
                    if (hay[i + j] != needle[j]) { match = false; break; }
                }
                if (match) return true;
            }
            return false;
        }

        private static readonly byte[] K_STARTED = Encoding.ASCII.GetBytes("\"task_started\"");
        private static readonly byte[] K_COMPLETE = Encoding.ASCII.GetBytes("\"task_complete\"");
        private static readonly byte[] K_ABORTED = Encoding.ASCII.GetBytes("\"turn_aborted\"");
        private static readonly byte[] K_USERMSG = Encoding.ASCII.GetBytes("\"user_message\"");
        private static readonly byte[] K_USERROLE = Encoding.ASCII.GetBytes("\"user\"");
        private static readonly byte[] K_RESPONSEITEM = Encoding.ASCII.GetBytes("\"response_item\"");
        private static readonly byte[] K_TOKENS = Encoding.ASCII.GetBytes("\"token_count\"");
        private static readonly byte[] K_RATELIM = Encoding.ASCII.GetBytes("\"rate_limits\"");

        private RolloutCacheEntry UpdateRolloutCache(string path, bool forceCheck, DateTime fallbackUtc)
        {
            RolloutCacheEntry entry;
            if (!_rolloutCache.TryGetValue(path, out entry))
            {
                entry = new RolloutCacheEntry();
                _rolloutCache[path] = entry;
            }

            long size;
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists) return entry;
                size = fi.Length;
            }
            catch { return entry; }

            if (size < entry.Offset)
            {
                entry = new RolloutCacheEntry();
                _rolloutCache[path] = entry;
            }
            if (size == entry.Offset)
                return entry;

            // Reuse 32 KB buffer and MemoryStream so polling allocates almost zero heap memory!
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    fs.Seek(entry.Offset, SeekOrigin.Begin);
                    byte[] buf = _readBuf;
                    _lineBuf.SetLength(0);
                    bool skippingHuge = false;
                    long pos = entry.Offset;
                    long lastCommittedPos = entry.Offset;

                    int n;
                    while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                    {
                        int segStart = 0;
                        for (int i = 0; i < n; i++)
                        {
                            if (buf[i] == (byte)'\n')
                            {
                                int segLen = i - segStart;
                                long lineEndPos = pos + i + 1;
                                if (!skippingHuge)
                                {
                                    if (_lineBuf.Length == 0)
                                    {
                                        if (segLen > 20 &&
                                            (ContainsBytes(buf, segStart, segLen, K_STARTED) ||
                                             ContainsBytes(buf, segStart, segLen, K_COMPLETE) ||
                                             ContainsBytes(buf, segStart, segLen, K_ABORTED) ||
                                             ContainsBytes(buf, segStart, segLen, K_USERMSG) ||
                                             (ContainsBytes(buf, segStart, segLen, K_USERROLE) && ContainsBytes(buf, segStart, segLen, K_RESPONSEITEM)) ||
                                             ContainsBytes(buf, segStart, segLen, K_TOKENS) ||
                                             ContainsBytes(buf, segStart, segLen, K_RATELIM)))
                                        {
                                            ProcessEventLine(Encoding.UTF8.GetString(buf, segStart, segLen), entry, fallbackUtc);
                                        }
                                    }
                                    else if (_lineBuf.Length + segLen <= 262144)
                                    {
                                        _lineBuf.Write(buf, segStart, segLen);
                                        byte[] lb = _lineBuf.GetBuffer();
                                        int lLen = (int)_lineBuf.Length;
                                        if (lLen > 20 &&
                                            (ContainsBytes(lb, 0, lLen, K_STARTED) ||
                                             ContainsBytes(lb, 0, lLen, K_COMPLETE) ||
                                             ContainsBytes(lb, 0, lLen, K_ABORTED) ||
                                             ContainsBytes(lb, 0, lLen, K_USERMSG) ||
                                             (ContainsBytes(lb, 0, lLen, K_USERROLE) && ContainsBytes(lb, 0, lLen, K_RESPONSEITEM)) ||
                                             ContainsBytes(lb, 0, lLen, K_TOKENS) ||
                                             ContainsBytes(lb, 0, lLen, K_RATELIM)))
                                        {
                                            ProcessEventLine(Encoding.UTF8.GetString(lb, 0, lLen), entry, fallbackUtc);
                                        }
                                    }
                                }
                                _lineBuf.SetLength(0);
                                skippingHuge = false;
                                lastCommittedPos = lineEndPos;
                                segStart = i + 1;
                            }
                        }

                        if (!skippingHuge && segStart < n)
                        {
                            int rem = n - segStart;
                            if (_lineBuf.Length + rem > 262144)
                            {
                                _lineBuf.SetLength(0);
                                skippingHuge = true;
                            }
                            else
                            {
                                _lineBuf.Write(buf, segStart, rem);
                            }
                        }
                        pos += n;
                    }

                    _lineBuf.SetLength(0);
                    entry.Offset = lastCommittedPos;
                }
            }
            catch { }

            return entry;
        }

        private static long? ValidTokens(object value)
        {
            long result;
            if (value == null || !long.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),
                NumberStyles.None,CultureInfo.InvariantCulture,out result)) return null;
            return result >= 0 ? (long?)result : null;
        }

        private static void PruneTokenUsage(RolloutCacheEntry entry, long now)
        {
            long oldest = now - 108000;
            entry.Usage.RemoveAll(delegate(ChatUsageSample sample) { return sample.UtcEpoch < oldest; });
            var expired = new List<string>();
            foreach (KeyValuePair<string, long> seen in entry.SeenTokenEvents)
                if (seen.Value < oldest) expired.Add(seen.Key);
            foreach (string key in expired) entry.SeenTokenEvents.Remove(key);
        }

        private static long LocalBoundaryEpoch(DateTime day, TimeZoneInfo zone)
        {
            DateTime boundary = DateTime.SpecifyKind(day.Date,DateTimeKind.Unspecified);
            // Some zones change offset at midnight. Use the first valid instant on that date.
            while (zone.IsInvalidTime(boundary)) boundary = boundary.AddMinutes(1);
            DateTime utc;
            if (zone.IsAmbiguousTime(boundary))
            {
                TimeSpan[] offsets = zone.GetAmbiguousTimeOffsets(boundary);
                utc = new DateTimeOffset(boundary, offsets[0] > offsets[1] ? offsets[0] : offsets[1]).UtcDateTime;
            }
            else utc = TimeZoneInfo.ConvertTimeToUtc(boundary,zone);
            return (long)(utc - new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;
        }

        internal static void GetLocalDayUsageWindow(long now, TimeZoneInfo zone, out long start, out long end)
        {
            DateTime utc = new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(now);
            DateTime day = TimeZoneInfo.ConvertTimeFromUtc(utc,zone).Date;
            start = LocalBoundaryEpoch(day,zone);
            end = Math.Min(now + 1,LocalBoundaryEpoch(day.AddDays(1),zone));
        }

        private static void RecordTokenUsage(RolloutCacheEntry entry, Dictionary<string,object> payload, string ts, string line)
        {
            var info = Val(payload,"info") as Dictionary<string,object>;
            var total = Val(info,"total_token_usage") as Dictionary<string,object>;
            var last = Val(info,"last_token_usage") as Dictionary<string,object>;
            long? current = ValidTokens(Val(total,"total_tokens"));
            long? delta = ValidTokens(Val(last,"total_tokens"));
            if (!current.HasValue) return;
            DateTime? time = ParseIsoUtc(ts);
            long now = NowEpoch();
            long? epoch = time.HasValue ? (long?)((long)(time.Value - new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds) : null;
            string eventId = null;
            if (epoch.HasValue)
            {
                if (epoch.Value > now + 1) return;
                // Old records encountered during initial scanning still establish a baseline.
                // Once recent records have been read, a stale replay must not roll it back.
                if (epoch.Value < now - 108000 && entry.LastTokenEventEpoch.GetValueOrDefault() >= now - 108000) return;
                if (epoch.Value >= now - 108000 && !string.IsNullOrEmpty(line))
                {
                    // Fingerprint the entire token event (including original timestamp and all counters),
                    // not its rounded timestamp or count alone. Only exact replays share this identity.
                    using (var sha = SHA256.Create())
                        eventId = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(line.TrimEnd('\r'))));
                    if (entry.SeenTokenEvents.ContainsKey(eventId)) return;
                    entry.SeenTokenEvents.Add(eventId, epoch.Value);
                }
                if (!entry.LastTokenEventEpoch.HasValue || epoch.Value > entry.LastTokenEventEpoch.Value)
                    entry.LastTokenEventEpoch = epoch.Value;
            }
            long? previous = entry.LastCumulativeTokens;
            entry.LastCumulativeTokens = current;
            // Codex can emit the same aggregate snapshot more than once.
            // No progress means no new usage; rollback is an ambiguous reset,
            // so establish a new baseline without counting it.
            if (previous.HasValue && current.Value <= previous.Value) return;
            long maxDelta = previous.HasValue ? current.Value - previous.Value : current.Value;
            // A skipped record can make the cumulative gap larger than last usage.
            // Never distribute that gap over an invented timestamp.
            if (!delta.HasValue || delta.Value <= 0 || delta.Value > maxDelta) return;
            if (!epoch.HasValue || epoch.Value < now - 108000) return;
            entry.Usage.Add(new ChatUsageSample { UtcEpoch = epoch.Value, Tokens = delta.Value, EventId = eventId });
        }

        private void ProcessEventLine(string line, RolloutCacheEntry entry, DateTime fallbackUtc)
        {
            try
            {
                Dictionary<string, object> obj = _ser.Deserialize<Dictionary<string, object>>(line);
                if (obj == null) return;
                string ts = obj.ContainsKey("timestamp") ? Convert.ToString(obj["timestamp"]) : null;
                string type = obj.ContainsKey("type") ? Convert.ToString(obj["type"]) : null;
                if (!obj.ContainsKey("payload")) return;
                Dictionary<string, object> pl = obj["payload"] as Dictionary<string, object>;
                if (pl == null) return;

                if (type == "event_msg" && Convert.ToString(Val(pl,"type")) == "token_count")
                    RecordTokenUsage(entry, pl, ts, line);

                if (type == "response_item" && Equals(Val(pl,"type"),"message") && Equals(Val(pl,"role"),"user"))
                    entry.LastUserMsgTs = ts;

                if (pl.ContainsKey("rate_limits") && pl["rate_limits"] is Dictionary<string, object>)
                {
                    Dictionary<string, object> rl = (Dictionary<string, object>)pl["rate_limits"];
                    DateTime? rlDt = ParseIsoUtc(ts);
                    // Independently bind both complete typed windows from this very event.
                    // Missing/malformed latest values invalidate the evidence; do not mix
                    // primary and secondary values retained from different token reports.
                    string limitId=Val(rl,"limit_id") as string;
                    // The server also emits a separate premium bucket, sometimes
                    // null/null immediately before task_complete. It is not a new
                    // ordinary Codex window and must not overwrite that evidence.
                    // An incomplete *Codex* report, or unknown bucket with windows,
                    // does invalidate; never combine partial values.
                    bool ordinary=string.Equals(limitId,"codex",StringComparison.OrdinalIgnoreCase);
                    if (ordinary || (string.IsNullOrEmpty(limitId) && (Val(rl,"primary")!=null || Val(rl,"secondary")!=null)))
                    {
                        entry.ExactQuotaTs = null;
                        entry.ExactPrimaryUsed = entry.ExactSecondaryUsed = null;
                        entry.ExactPrimaryReset = entry.ExactSecondaryReset = null;
                        double pUsed, sUsed; long pReset, sReset;
                        if (ordinary && rlDt.HasValue && TryExactWindow(Val(rl,"primary") as Dictionary<string,object>,300,out pUsed,out pReset) &&
                            TryExactWindow(Val(rl,"secondary") as Dictionary<string,object>,10080,out sUsed,out sReset))
                        {
                            entry.ExactQuotaTs=rlDt; entry.ExactPrimaryUsed=pUsed; entry.ExactPrimaryReset=pReset;
                            entry.ExactSecondaryUsed=sUsed; entry.ExactSecondaryReset=sReset;
                        }
                    }
                    bool hasData = false;
                    if (rl.ContainsKey("primary") && rl["primary"] is Dictionary<string, object>)
                    {
                        Dictionary<string, object> p = (Dictionary<string, object>)rl["primary"];
                        if (p.ContainsKey("used_percent") && p["used_percent"] != null)
                        {
                            entry.Used5h = Convert.ToDouble(p["used_percent"], CultureInfo.InvariantCulture);
                            hasData = true;
                        }
                        if (p.ContainsKey("resets_at") && p["resets_at"] != null)
                            entry.Reset5h = Convert.ToInt64(p["resets_at"], CultureInfo.InvariantCulture);
                    }
                    if (rl.ContainsKey("secondary") && rl["secondary"] is Dictionary<string, object>)
                    {
                        Dictionary<string, object> s = (Dictionary<string, object>)rl["secondary"];
                        if (s.ContainsKey("used_percent") && s["used_percent"] != null)
                        {
                            entry.Used7d = Convert.ToDouble(s["used_percent"], CultureInfo.InvariantCulture);
                            hasData = true;
                        }
                        if (s.ContainsKey("resets_at") && s["resets_at"] != null)
                            entry.Reset7d = Convert.ToInt64(s["resets_at"], CultureInfo.InvariantCulture);
                    }
                    if (rl.ContainsKey("plan_type") && rl["plan_type"] != null)
                        entry.PlanType = Convert.ToString(rl["plan_type"]);
                    if (hasData)
                        entry.LastRlTs = rlDt.HasValue ? rlDt : fallbackUtc;
                }

                if (type == "event_msg" && pl.ContainsKey("type"))
                {
                    string pt = Convert.ToString(pl["type"]);
                    if (pt == "task_started")
                    {
                        entry.LastStartedTs = ts;
                    }
                    else if (pt == "task_complete")
                    {
                        entry.LastCompleteTs = ts;
                        entry.LastCompleteErrCode = null;
                        entry.LastCompleteErrMsg = null;
                        entry.LastCompleteRetryEpoch = null;
                        if (pl.ContainsKey("error") && pl["error"] is Dictionary<string, object>)
                        {
                            Dictionary<string, object> err = (Dictionary<string, object>)pl["error"];
                            if (err.ContainsKey("codex_error_info") && err["codex_error_info"] != null)
                                entry.LastCompleteErrCode = Convert.ToString(err["codex_error_info"]);
                            if (err.ContainsKey("message") && err["message"] != null)
                                entry.LastCompleteErrMsg = Convert.ToString(err["message"]);
                        }
                        if (IsUsageLimitError(entry.LastCompleteErrCode,entry.LastCompleteErrMsg))
                            entry.LastCompleteRetryEpoch = ParseRetryEpoch(entry.LastCompleteErrMsg) ??
                                RecoverTimeOnlyRetry(entry.LastCompleteErrCode,entry.LastCompleteErrMsg,ParseIsoUtc(ts),
                                    entry.ExactQuotaTs,entry.ExactPrimaryUsed,entry.ExactPrimaryReset,entry.ExactSecondaryUsed,entry.ExactSecondaryReset);
                    }
                    else if (pt == "turn_aborted")
                    {
                        entry.LastAbortedTs = ts;
                    }
                    else if (pt == "user_message")
                    {
                        entry.LastUserMsgTs = ts;
                        if (string.IsNullOrEmpty(entry.FirstUserText) && pl.ContainsKey("message") && pl["message"] != null)
                        {
                            string msg = Convert.ToString(pl["message"]).Replace('\r', ' ').Replace('\n', ' ').Trim();
                            if (msg.Length > 0)
                                entry.FirstUserText = msg.Length > 64 ? msg.Substring(0, 64) + "…" : msg;
                        }
                    }
                }
            }
            catch { }
        }

        private static bool IsUsageLimitError(string code, string msg)
        {
            if (code == "usage_limit_exceeded") return true;
            if (string.IsNullOrEmpty(msg)) return false;
            string l = msg.ToLowerInvariant();
            return l.Contains("usage limit") || l.Contains("rate limit") || l.Contains("hit your usage");
        }

        private static DateTime? ParseIsoUtc(string ts)
        {
            if (string.IsNullOrEmpty(ts)) return null;
            DateTimeOffset dto;
            if (DateTimeOffset.TryParse(ts, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out dto))
                return dto.UtcDateTime;
            return null;
        }

        private static bool TryExactNumber(object obj,out double value)
        {
            value=0;
            if (!(obj is int || obj is long || obj is double || obj is decimal || obj is float)) return false;
            value=Convert.ToDouble(obj,CultureInfo.InvariantCulture);
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool TryExactWindow(Dictionary<string,object> d,int minutes,out double used,out long reset)
        {
            used=0; reset=0; double window, epoch;
            if (d==null || !TryExactNumber(Val(d,"used_percent"),out used) || used<0 || used>100 ||
                !TryExactNumber(Val(d,"window_minutes"),out window) || window!=minutes ||
                !TryExactNumber(Val(d,"resets_at"),out epoch) || epoch<=0 || epoch>253402300799d || epoch!=Math.Floor(epoch)) return false;
            reset=(long)epoch; return true;
        }

        // The server may show only "try again at 1:28 PM". Never invent its date
        // from the current clock or the new account window. Corroborate that local
        // minute with both typed quota windows observed immediately before this
        // exact usage-limit completion in the same rollout. No observed historical
        // evidence -> no inferred retry. Weekly exhaustion is not a primary reset.
        internal static long? RecoverTimeOnlyRetry(string code,string message,DateTime? completed,DateTime? observed,
            double? primaryUsed,long? primaryReset,double? secondaryUsed,long? secondaryReset)
        {
            if (code!="usage_limit_exceeded" || string.IsNullOrEmpty(message) || !completed.HasValue || !observed.HasValue ||
                observed.Value>completed.Value || (completed.Value-observed.Value).TotalSeconds>120 ||
                !primaryUsed.HasValue || double.IsNaN(primaryUsed.Value) || primaryUsed.Value<99 || primaryUsed.Value>100 ||
                !secondaryUsed.HasValue || double.IsNaN(secondaryUsed.Value) || secondaryUsed.Value<0 || secondaryUsed.Value>=99 ||
                !primaryReset.HasValue || !secondaryReset.HasValue) return null;
            long completedEpoch=(long)(completed.Value-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;
            if (primaryReset.Value<=completedEpoch || primaryReset.Value-completedEpoch>6*3600 || secondaryReset.Value<=completedEpoch) return null;
            Match m=Regex.Match(message,@"\btry again at\s+(\d{1,2}):(\d{2})\s*(AM|PM)\b",RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            int hour=int.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture),minute=int.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture);
            if (hour<1 || hour>12 || minute<0 || minute>59) return null;
            hour=hour%12+(m.Groups[3].Value.Equals("PM",StringComparison.OrdinalIgnoreCase)?12:0);
            DateTime local=DateTimeOffset.FromUnixTimeSeconds(primaryReset.Value).LocalDateTime;
            return local.Hour==hour && local.Minute==minute ? primaryReset : null;
        }

        private static long? ParseRetryEpoch(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return null;
            Match m = Regex.Match(msg, @"try again at ([A-Za-z]+)\s+(\d+)(?:st|nd|rd|th)?,?\s+(\d{4})\s+(\d{1,2}):(\d{2})\s*(AM|PM)", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            string[] mons = { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" };
            int mon = Array.IndexOf(mons, m.Groups[1].Value.Substring(0, 3).ToLowerInvariant()) + 1;
            if (mon <= 0) return null;
            int day = int.Parse(m.Groups[2].Value);
            int year = int.Parse(m.Groups[3].Value);
            int hr = int.Parse(m.Groups[4].Value) % 12;
            if (m.Groups[6].Value.ToUpperInvariant() == "PM") hr += 12;
            int min = int.Parse(m.Groups[5].Value);
            try
            {
                DateTime local = new DateTime(year, mon, day, hr, min, 0, DateTimeKind.Local);
                return (long)(local.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            }
            catch { return null; }
        }

        private CodexSnapshot _cachedSpend;
        // Prior live observation is evidence for reset detection only, never dispatch permission.
        private CodexSnapshot _resetBaseline;
        private long _nextSpendRead;
        private string _spendHome;
        private bool _spendWatchRunning;
        private long _nextBoundarySpendRead;
        private long? _observedQuotaResetWindow;
        private long? _observedQuotaResetAt;
        private static readonly object ExeLock = new object();
        private static string _verifiedBundledExe;
        private static long _retryExeAt;

        private static string ResolveQueueExe()
        {
            lock (ExeLock)
            {
                if (!string.IsNullOrEmpty(_verifiedBundledExe) && File.Exists(_verifiedBundledExe)) return _verifiedBundledExe;
                if (NowEpoch() < _retryExeAt) return null;
                _retryExeAt = NowEpoch() + 30;
                return _verifiedBundledExe = FindBundledCodexExe();
            }
        }

        private static object Val(Dictionary<string,object> d, string k)
        {
            object v;
            return d != null && d.TryGetValue(k, out v) ? v : null;
        }

        private static bool? Flag(Dictionary<string,object> d, string k)
        {
            object v = Val(d,k);
            return v is bool ? (bool?)v : null;
        }

        private static decimal? Amount(object value)
        {
            decimal result;
            return value != null && decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out result) && result >= 0 ? (decimal?)result : null;
        }

        private static void ReadLiveWindow(Dictionary<string,object> bucket,string name,out double? used,out long? reset)
        {
            var window = Val(bucket,name) as Dictionary<string,object>;
            decimal? percent = Amount(Val(window,"usedPercent"));
            long epoch;
            used = percent.HasValue && percent.Value <= 100 ? (double?)percent.Value : null;
            reset = long.TryParse(Convert.ToString(Val(window,"resetsAt"),CultureInfo.InvariantCulture),out epoch) && epoch > 0 ? (long?)epoch : null;
        }

        private static void ApplyLiveQuotaDisplay(CodexSnapshot snap)
        {
            if (!snap.LivePrimaryUsed.HasValue && !snap.LiveSecondaryUsed.HasValue) return;
            snap.HasRateLimits = true;
            snap.HasPrimaryQuota = snap.LivePrimaryUsed.HasValue;
            snap.HasSecondaryQuota = snap.LiveSecondaryUsed.HasValue;
            snap.Used5hPct = snap.LivePrimaryUsed ?? 0;
            snap.UsedWeeklyPct = snap.LiveSecondaryUsed ?? 0;
            snap.Reset5hEpoch = snap.LivePrimaryReset;
            snap.ResetWeeklyEpoch = snap.LiveSecondaryReset;
            snap.WeeklyBlocked = snap.LiveSecondaryUsed >= 100;
        }

        // Do not infer backend ordinaryUsageAllowed from quotas. Live windows support only the narrow
        // no-paid-balance eligibility fallback; explicit denial always wins.
        public static bool ApplySpendResponse(CodexSnapshot snap, Dictionary<string,object> result, long observedEpoch)
        {
            if (snap == null) return false;
            snap.QuotaObservedEpoch = null;
            snap.OrdinaryUsageAllowed = null;
            snap.SpendControlReached = null;
            snap.HasCredits = null;
            snap.UnlimitedCredits = null;
            snap.CreditBalance = null;
            snap.WorkspaceSpendBlocked = false;
            snap.OrdinaryPermissionMalformed = false;
            snap.ReportedRateLimitReached = false;
            snap.LivePrimaryUsed = snap.LiveSecondaryUsed = null;
            snap.LivePrimaryReset = snap.LiveSecondaryReset = null;
            if (result == null || observedEpoch <= 0) return false;
            var bucket = Val(result, "rateLimits") as Dictionary<string, object>;
            var buckets = Val(result, "rateLimitsByLimitId") as Dictionary<string, object>;
            // Use the ordinary Codex bucket, not a feature-specific metered alias.
            var codex = Val(buckets, "codex") as Dictionary<string, object>;
            if (codex != null) bucket = codex;
            if (bucket == null) return false;
            string limitId = Val(bucket,"limitId") as string;
            if (!string.IsNullOrEmpty(limitId) && !string.Equals(limitId,"codex",StringComparison.OrdinalIgnoreCase)) return false;
            snap.OrdinaryUsageAllowed = Flag(result, "ordinaryUsageAllowed");
            object ordinary = Val(result,"ordinaryUsageAllowed");
            snap.OrdinaryPermissionMalformed = ordinary != null && !(ordinary is bool);
            snap.SpendControlReached = Flag(bucket, "spendControlReached");
            var credits = Val(bucket,"credits") as Dictionary<string,object>;
            snap.HasCredits = Flag(credits, "hasCredits");
            snap.UnlimitedCredits = Flag(credits, "unlimited");
            snap.CreditBalance = Amount(Val(credits,"balance"));
            string reached = Val(bucket,"rateLimitReachedType") as string;
            snap.ReportedRateLimitReached = !string.IsNullOrEmpty(reached);
            if (!string.IsNullOrEmpty(reached) && reached != "rate_limit_reached")
                snap.WorkspaceSpendBlocked = true;
            var individual = Val(bucket,"individualLimit") as Dictionary<string,object>;
            if (individual != null)
            {
                string limit = Convert.ToString(Val(individual,"limit"), CultureInfo.InvariantCulture);
                decimal? cap = Amount(limit), used = Amount(Val(individual,"used"));
                if (limit != "unlimited" && (!cap.HasValue || !used.HasValue || used.Value >= cap.Value))
                    snap.WorkspaceSpendBlocked = true;
            }
            double? primary,secondary; long? primaryReset,secondaryReset;
            ReadLiveWindow(bucket,"primary",out primary,out primaryReset);
            ReadLiveWindow(bucket,"secondary",out secondary,out secondaryReset);
            snap.LivePrimaryUsed = primary; snap.LiveSecondaryUsed = secondary;
            snap.LivePrimaryReset = primaryReset; snap.LiveSecondaryReset = secondaryReset;
            ApplyLiveQuotaDisplay(snap);
            snap.QuotaObservedEpoch = observedEpoch;
            return snap.OrdinaryUsageAllowed.HasValue || CanAttemptWithoutCredits(snap,observedEpoch) || IsOrdinaryUsageBlocked(snap,observedEpoch);
        }

        private static bool Fresh(CodexSnapshot snap, long now)
        {
            return snap != null && snap.QuotaObservedEpoch.HasValue &&
                snap.QuotaObservedEpoch.Value <= now && now - snap.QuotaObservedEpoch.Value <= 90;
        }

        public static bool IsOrdinaryUsageBlocked(CodexSnapshot snap, long now)
        {
            if (!Fresh(snap,now) || snap.OrdinaryPermissionMalformed || snap.OrdinaryUsageAllowed == true) return false;
            if (snap.OrdinaryUsageAllowed == false) return true;
            // With explicit opt-out, a live ordinary window at exactly the quota ceiling is
            // a known exhausted window, not a guessed timer or a claim that credits were spent.
            return (snap.LivePrimaryUsed == 100 && snap.LivePrimaryReset.HasValue && snap.LivePrimaryReset > now) ||
                   (snap.LiveSecondaryUsed == 100 && snap.LiveSecondaryReset.HasValue && snap.LiveSecondaryReset > now);
        }

        public static bool CanAttemptWithoutCredits(CodexSnapshot snap,long now)
        {
            if (!Fresh(snap,now) || snap.WorkspaceSpendBlocked || snap.SpendControlReached == true) return false;
            if (snap.OrdinaryUsageAllowed == true) return true;
            return snap.OrdinaryUsageAllowed == null && !snap.OrdinaryPermissionMalformed && !snap.ReportedRateLimitReached &&
                snap.HasCredits == false && snap.UnlimitedCredits == false && snap.CreditBalance == 0 &&
                snap.LivePrimaryUsed.HasValue && snap.LivePrimaryUsed.Value < 100 && snap.LiveSecondaryUsed.HasValue && snap.LiveSecondaryUsed.Value < 100 &&
                snap.LivePrimaryReset.HasValue && snap.LivePrimaryReset.Value > now && snap.LiveSecondaryReset.HasValue && snap.LiveSecondaryReset.Value > now;
        }

        public static bool CanUseCreditsNow(CodexSnapshot snap, long now)
        {
            return Fresh(snap,now) && snap.OrdinaryUsageAllowed == false &&
                !snap.WorkspaceSpendBlocked && snap.SpendControlReached == false &&
                snap.HasCredits == true && (snap.UnlimitedCredits == true || snap.CreditBalance > 0);
        }

        public static bool CanDispatch(CodexSnapshot snap, bool allowCredits, long now)
        {
            if (!Fresh(snap,now) || snap.WorkspaceSpendBlocked || snap.SpendControlReached == true) return false;
            return CanAttemptWithoutCredits(snap,now) || (allowCredits && CanUseCreditsNow(snap,now));
        }

        private static void CopySpend(CodexSnapshot to, CodexSnapshot from)
        {
            to.QuotaObservedEpoch = from.QuotaObservedEpoch;
            to.OrdinaryUsageAllowed = from.OrdinaryUsageAllowed;
            to.SpendControlReached = from.SpendControlReached;
            to.HasCredits = from.HasCredits;
            to.UnlimitedCredits = from.UnlimitedCredits;
            to.CreditBalance = from.CreditBalance;
            to.WorkspaceSpendBlocked = from.WorkspaceSpendBlocked;
            to.OrdinaryPermissionMalformed = from.OrdinaryPermissionMalformed;
            to.ReportedRateLimitReached = from.ReportedRateLimitReached;
            to.LivePrimaryUsed = from.LivePrimaryUsed; to.LiveSecondaryUsed = from.LiveSecondaryUsed;
            to.LivePrimaryReset = from.LivePrimaryReset; to.LiveSecondaryReset = from.LiveSecondaryReset;
            ApplyLiveQuotaDisplay(to);
        }

        internal static bool IsLiveReset(long? previousWindow,double? previousUsed,long? currentWindow,double? currentUsed,long now)
        {
            return previousWindow.HasValue && previousWindow.Value > 0 && currentWindow.HasValue &&
                currentWindow.Value > previousWindow.Value && currentWindow.Value > now && previousUsed.HasValue &&
                currentUsed.HasValue && currentUsed.Value < previousUsed.Value && currentUsed.Value < 100;
        }

        internal static CodexSnapshot KeepResetBaseline(CodexSnapshot previous,CodexSnapshot sample,long now)
        {
            // A failed/partial stdio read at rollover must not erase the last complete pair.
            // Retain at most two minutes (and only within the exact same profile); its permission
            // flags are intentionally never copied back into the live quota sample.
            if(sample==null||string.IsNullOrEmpty(sample.ActiveCodexHome))return null;
            if(Fresh(sample,now)&&!sample.OrdinaryPermissionMalformed&&
                sample.LivePrimaryUsed.HasValue&&sample.LivePrimaryReset.HasValue&&
                sample.LiveSecondaryUsed.HasValue&&sample.LiveSecondaryReset.HasValue)return sample;
            if(previous!=null&&string.Equals(previous.ActiveCodexHome,sample.ActiveCodexHome,StringComparison.OrdinalIgnoreCase)&&
                previous.QuotaObservedEpoch.HasValue&&previous.QuotaObservedEpoch.Value<=now&&now-previous.QuotaObservedEpoch.Value<=120)return previous;
            return null;
        }

        private void ReadCachedSpendPermission(CodexSnapshot snap, long now, bool watchRunning)
        {
            bool homeChanged = _spendHome != snap.ActiveCodexHome;
            if (homeChanged) { _observedQuotaResetWindow = null; _observedQuotaResetAt = null; _resetBaseline = null; }
            bool boundary = _cachedSpend != null && now >= _nextBoundarySpendRead &&
                ((_cachedSpend.LivePrimaryReset.HasValue && _cachedSpend.LivePrimaryReset <= now && _cachedSpend.QuotaObservedEpoch < _cachedSpend.LivePrimaryReset) ||
                 (_cachedSpend.LiveSecondaryReset.HasValue && _cachedSpend.LiveSecondaryReset <= now && _cachedSpend.QuotaObservedEpoch < _cachedSpend.LiveSecondaryReset));
            if (_cachedSpend == null || now >= _nextSpendRead || homeChanged || boundary || (watchRunning && !_spendWatchRunning))
            {
                // Compare a new live window to the last known identity. On startup the latest
                // transcript is merely prior evidence, never authority for the new quota.
                CodexSnapshot baseline=KeepResetBaseline(_resetBaseline,new CodexSnapshot{ActiveCodexHome=snap.ActiveCodexHome},now);
                CodexSnapshot last=baseline??(!homeChanged ? _cachedSpend : null);
                long? old5 = (last!=null ? last.LivePrimaryReset : null) ?? snap.Reset5hEpoch;
                long? old7 = (last!=null ? last.LiveSecondaryReset : null) ?? snap.ResetWeeklyEpoch;
                double? used5 = (last!=null ? last.LivePrimaryUsed : null) ?? (snap.HasPrimaryQuota ? (double?)snap.Used5hPct : null);
                double? used7 = (last!=null ? last.LiveSecondaryUsed : null) ?? (snap.HasSecondaryQuota ? (double?)snap.UsedWeeklyPct : null);
                _spendHome = snap.ActiveCodexHome;
                _nextSpendRead = now + (watchRunning ? 10 : 15);
                _nextBoundarySpendRead = now + 10;
                _cachedSpend = new CodexSnapshot { ActiveCodexHome = snap.ActiveCodexHome };
                RefreshSpendPermission(_cachedSpend);
                long observed = NowEpoch();
                _resetBaseline=KeepResetBaseline(baseline,_cachedSpend,observed);
                if (CanAttemptWithoutCredits(_cachedSpend,observed))
                {
                    bool reset5 = IsLiveReset(old5,used5,_cachedSpend.LivePrimaryReset,_cachedSpend.LivePrimaryUsed,observed);
                    bool reset7 = IsLiveReset(old7,used7,_cachedSpend.LiveSecondaryReset,_cachedSpend.LiveSecondaryUsed,observed);
                    long? identity = reset7 && (used7 >= 99.9 || !reset5) ? old7 : reset5 ? old5 : null;
                    if (identity.HasValue && identity != _observedQuotaResetWindow)
                    {
                        _observedQuotaResetWindow = identity;
                        _observedQuotaResetAt = observed;
                    }
                }
            }
            _spendWatchRunning = watchRunning;
            CopySpend(snap,_cachedSpend);
            if (_observedQuotaResetAt.HasValue && now - _observedQuotaResetAt.Value <= 6 * 3600)
            {
                snap.ObservedResetWindowEpoch = _observedQuotaResetWindow;
                snap.ObservedResetAtEpoch = _observedQuotaResetAt;
            }
        }

        public static bool RefreshSpendPermission(CodexSnapshot snap)
        {
            return RefreshSpendPermission(snap, null);
        }

        public static bool RefreshSpendPermission(CodexSnapshot snap, ThreadInfo ti)
        {
            if (snap == null) return false;
            ApplySpendResponse(snap,null,0);
            string home = ti == null ? snap.ActiveCodexHome : ThreadHome(ti);
            if (string.IsNullOrEmpty(home) || !Directory.Exists(home)) return false;
            string exe = ResolveQueueExe();
            if (string.IsNullOrEmpty(exe)) return false;
            Guid id = Guid.Empty;
            if (ti != null && !Guid.TryParse(ti.Id,out id)) return false;

            // Use this signed installation's supported stdio endpoint, with the same profile
            // and selected thread's provider as queue. The desktop need not expose a daemon socket.
            // No session creation, purchases, login, reset-credit redemption or live turn.
            var psi = new ProcessStartInfo(exe,"app-server --stdio");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.EnvironmentVariables["CODEX_HOME"] = home;
            psi.RedirectStandardInput = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (var proc = new Process())
            using (var done = new ManualResetEvent(false))
            {
                proc.StartInfo = psi;
                Dictionary<string,object> response = null;
                bool initialized = false;
                bool accountFallback = false;
                bool sameHome = ti != null && !string.IsNullOrEmpty(snap.ActiveCodexHome) &&
                    string.Equals(Path.GetFullPath(home).TrimEnd('\\'),Path.GetFullPath(snap.ActiveCodexHome).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);
                proc.EnableRaisingEvents = true;
                var ser = new JavaScriptSerializer { MaxJsonLength = 256 * 1024 };
                proc.ErrorDataReceived += delegate { };
                proc.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    try
                    {
                        if (e.Data == null) { done.Set(); return; }
                        if (e.Data.Length > 256 * 1024) return;
                        var obj = ser.DeserializeObject(e.Data) as Dictionary<string,object>;
                        object rid = Val(obj,"id");
                        if (!(rid is int) && !(rid is long)) return;
                        int responseId = Convert.ToInt32(rid, CultureInfo.InvariantCulture);
                        if (responseId == 1 && !initialized)
                        {
                            if (Val(obj,"result") == null) { done.Set(); return; }
                            initialized = true;
                            proc.StandardInput.WriteLine("{\"method\":\"initialized\"}");
                            string target = ti == null ? "" : ",\"threadId\":\"" + id.ToString() + "\"";
                            proc.StandardInput.WriteLine("{\"id\":2,\"method\":\"account/rateLimits/read\",\"params\":{\"excludeResetCreditDetails\":true" + target + "}}");
                            proc.StandardInput.Flush();
                        }
                        else if (responseId == 2 && initialized)
                        {
                            response = Val(obj,"result") as Dictionary<string,object>;
                            // A newly started stdio server can read an on-disk thread but cannot
                            // resolve its targeted quota until the thread is loaded. Only this
                            // exact error permits a metadata-only identity check, never denial.
                            if (response == null && sameHome && IsMissingTargetQuotaThread(obj,id))
                            {
                                proc.StandardInput.WriteLine("{\"id\":3,\"method\":\"thread/read\",\"params\":{\"threadId\":\"" + id.ToString() + "\",\"includeTurns\":false}}");
                                proc.StandardInput.Flush();
                            }
                            else done.Set();
                        }
                        else if (responseId == 3 && initialized)
                        {
                            if (!IsVerifiedOpenAiQuotaThread(id,Val(obj,"result") as Dictionary<string,object>)) { done.Set(); return; }
                            accountFallback = true;
                            proc.StandardInput.WriteLine("{\"id\":4,\"method\":\"account/rateLimits/read\",\"params\":{\"excludeResetCreditDetails\":true}}");
                            proc.StandardInput.Flush();
                        }
                        else if (responseId == 4 && accountFallback)
                        {
                            response = Val(obj,"result") as Dictionary<string,object>;
                            done.Set();
                        }
                    }
                    catch { try { done.Set(); } catch { } }
                };
                try
                {
                    if (!proc.Start()) return false;
                    proc.BeginErrorReadLine();
                    proc.BeginOutputReadLine();
                    proc.StandardInput.WriteLine("{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"codextray\",\"title\":null,\"version\":\"1\"},\"capabilities\":null}}");
                    proc.StandardInput.Flush();
                    if (!done.WaitOne(6500)) return false;
                    long observed = NowEpoch();
                    bool parsed = ApplySpendResponse(snap,response,observed);
                    if (accountFallback && !CanUseVerifiedAccountQuota(snap,observed))
                    {
                        ApplySpendResponse(snap,null,0);
                        return false;
                    }
                    return parsed;
                }
                catch { return false; }
                finally
                {
                    try { proc.StandardInput.Close(); } catch { }
                    try { if (!proc.WaitForExit(250)) proc.Kill(); } catch { }
                }
            }
        }

        private static Dictionary<string, object> VerifiedInteractiveThread(string threadId, Dictionary<string, object> threadRead)
        {
            var thread = Val(threadRead, "thread") as Dictionary<string, object>;
            Guid expected, actual;
            if (!Guid.TryParse(threadId, out expected) || !Guid.TryParse(Val(thread, "id") as string, out actual) ||
                expected != actual || !IsInteractiveSource(Val(thread, "source") as string) || Flag(thread, "ephemeral") != false ||
                Val(thread, "parentThreadId") != null || Val(thread, "agentNickname") != null || Val(thread, "agentRole") != null)
                return null;
            return thread;
        }

        internal static bool IsMissingTargetQuotaThread(Dictionary<string,object> reply, Guid id)
        {
            var error = Val(reply,"error") as Dictionary<string,object>;
            return Convert.ToString(Val(error,"code"),CultureInfo.InvariantCulture) == "-32600" &&
                string.Equals(Val(error,"message") as string,"thread not found: " + id.ToString(),StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsVerifiedOpenAiQuotaThread(Guid id, Dictionary<string,object> result)
        {
            var thread = VerifiedInteractiveThread(id.ToString(),result);
            return thread != null && string.Equals(Val(thread,"modelProvider") as string,"openai",StringComparison.OrdinalIgnoreCase);
        }

        internal static bool CanUseVerifiedAccountQuota(CodexSnapshot snap,long now)
        {
            // Account-wide fallback is ordinary quota only, with explicitly zero paid balance.
            return CanAttemptWithoutCredits(snap,now) && !snap.ReportedRateLimitReached &&
                snap.HasCredits == false && snap.UnlimitedCredits == false && snap.CreditBalance == 0;
        }

        // The latest limited turn page must identify the active turn on this exact interactive thread.
        // Never infer a cancellable turn from a log timestamp, thread title, parent or child session.
        internal static string GetVerifiedRunningTurn(string threadId, Dictionary<string, object> threadRead,
                                                      Dictionary<string, object> turnsList)
        {
            var thread = VerifiedInteractiveThread(threadId, threadRead);
            if (thread == null || Val(Val(thread, "status") as Dictionary<string, object>, "type") as string != "active") return null;
            var data = Val(turnsList, "data") as System.Collections.IList;
            if (data == null || data.Count != 1) return null;
            var turn = data[0] as Dictionary<string, object>;
            string id = Val(turn, "id") as string;
            Guid turnId;
            return Guid.TryParse(id, out turnId) && Val(turn, "status") as string == "inProgress" && Val(turn, "completedAt") == null
                ? turnId.ToString() : null;
        }

        private static void WriteProxyLine(Process proxy, string request)
        {
            proxy.StandardInput.WriteLine(request);
            proxy.StandardInput.Flush();
        }

        private static Dictionary<string, object> WaitProxyResult(BlockingCollection<Dictionary<string, object>> replies, int id, int timeoutMs)
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < timeoutMs)
            {
                Dictionary<string, object> reply;
                if (!replies.TryTake(out reply, Math.Max(0, timeoutMs - (int)clock.ElapsedMilliseconds))) return null;
                object rid = Val(reply, "id");
                if ((rid is int || rid is long) && Convert.ToInt64(rid, CultureInfo.InvariantCulture) == id)
                    return Val(reply, "result") as Dictionary<string, object>;
            }
            return null;
        }

        // All requests use one supported proxy to the already-running daemon for the selected thread's home.
        // The callback must recheck the user's current settings before writing the exact interruption.
        // This is a best-effort turn stop; the daemon response acknowledges the request, not a billing cap.
        public static RunningStopResult TryInterruptRunningThread(ThreadInfo ti, Func<string, CodexSnapshot, Action, bool> sendAuthorized)
        {
            Guid threadId;
            if (ti == null || sendAuthorized == null || !Guid.TryParse(ti.Id, out threadId)) return RunningStopResult.Unconfirmed;
            try
            {
                string exe = ResolveQueueExe(), home = ThreadHome(ti);
                if (string.IsNullOrEmpty(exe) || string.IsNullOrEmpty(home) || !Directory.Exists(home)) return RunningStopResult.Unconfirmed;
                var psi = new ProcessStartInfo(exe, "app-server proxy") {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
                };
                psi.EnvironmentVariables["CODEX_HOME"] = home;
                using (var replies = new BlockingCollection<Dictionary<string, object>>(16))
                using (var proxy = new Process { StartInfo = psi })
                {
                    var ser = new JavaScriptSerializer { MaxJsonLength = 256 * 1024 };
                    proxy.ErrorDataReceived += delegate { };
                    proxy.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        try
                        {
                            if (e.Data == null) { replies.CompleteAdding(); return; }
                            if (e.Data.Length > ser.MaxJsonLength) return;
                            var reply = ser.DeserializeObject(e.Data) as Dictionary<string, object>;
                            object rid = Val(reply, "id");
                            if (rid is int || rid is long) replies.TryAdd(reply);
                        }
                        catch { }
                    };
                    try
                    {
                        if (!proxy.Start()) return RunningStopResult.Unconfirmed;
                        proxy.BeginOutputReadLine(); proxy.BeginErrorReadLine();
                        WriteProxyLine(proxy,"{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"codextray\",\"title\":null,\"version\":\"1\"},\"capabilities\":null}}");
                        if (WaitProxyResult(replies,1,3000) == null) return RunningStopResult.Unconfirmed;
                        WriteProxyLine(proxy,"{\"method\":\"initialized\"}");
                        string target = threadId.ToString();
                        WriteProxyLine(proxy,"{\"id\":2,\"method\":\"thread/read\",\"params\":{\"threadId\":\"" + target + "\",\"includeTurns\":false}}");
                        var read = WaitProxyResult(replies,2,3000);
                        var thread = VerifiedInteractiveThread(target,read);
                        if (thread == null) return RunningStopResult.Unconfirmed;
                        string status = Val(Val(thread,"status") as Dictionary<string,object>,"type") as string;
                        if (status != "active") return status == "idle" ? RunningStopResult.NotActive : RunningStopResult.Unconfirmed;
                        // Verify this thread's provider against the active daemon, not a different local app-server.
                        WriteProxyLine(proxy,"{\"id\":3,\"method\":\"account/rateLimits/read\",\"params\":{\"excludeResetCreditDetails\":true,\"threadId\":\"" + target + "\"}}");
                        var spend = new CodexSnapshot();
                        if (!ApplySpendResponse(spend,WaitProxyResult(replies,3,6500),NowEpoch())) return RunningStopResult.Unconfirmed;
                        if (!IsOrdinaryUsageBlocked(spend,NowEpoch())) return RunningStopResult.NotBlocked;
                        WriteProxyLine(proxy,"{\"id\":4,\"method\":\"thread/turns/list\",\"params\":{\"threadId\":\"" + target + "\",\"limit\":1,\"sortDirection\":\"desc\",\"itemsView\":\"notLoaded\"}}");
                        string turn = GetVerifiedRunningTurn(target,read,WaitProxyResult(replies,4,3000));
                        if (turn == null) return RunningStopResult.Unconfirmed;
                        // The immutable turn id prevents an interrupt from targeting a newer turn even if
                        // this one finishes during the final local authorization check.
                        if (!sendAuthorized(turn,spend,delegate {
                            WriteProxyLine(proxy,"{\"id\":5,\"method\":\"turn/interrupt\",\"params\":{\"threadId\":\"" + target + "\",\"turnId\":\"" + turn + "\"}}");
                        })) return RunningStopResult.Suppressed;
                        return WaitProxyResult(replies,5,3000) != null ? RunningStopResult.Requested : RunningStopResult.Unconfirmed;
                    }
                    finally
                    {
                        try { proxy.StandardInput.Close(); } catch { }
                        // Only the disposable proxy launched here may be terminated if its stdio won't close;
                        // never stop the daemon or kill a user's Codex process to cancel a turn.
                        try { if (!proxy.WaitForExit(300)) proxy.Kill(); } catch { }
                    }
                }
            }
            catch { return RunningStopResult.Unconfirmed; }
        }

        public static bool HasNewUserMessage(ThreadInfo ti, long fromOffset, string text)
        {
            if (ti == null || string.IsNullOrEmpty(ti.FilePath) || fromOffset < 0 || string.IsNullOrEmpty(text)) return false;
            string expected = text.Replace("\r\n","\n");
            try
            {
                using (var fs = new FileStream(ti.FilePath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fromOffset > fs.Length || fs.Length - fromOffset > 16L * 1024L * 1024L) return false;
                    fs.Position = fromOffset;
                    if (fromOffset > 0)
                    {
                        fs.Position--;
                        if (fs.ReadByte() != 10)
                        {
                            // The old final record was incomplete. Its eventual text is not
                            // evidence that this attempt appended a NEW user message.
                            int b;
                            do { b = fs.ReadByte(); } while (b != 10 && b >= 0);
                        }
                    }
                    var ser = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 };
                    using (var reader = new StreamReader(fs,new UTF8Encoding(false,true)))
                    {
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            if (line.Length > ser.MaxJsonLength || (line.IndexOf("user_message",StringComparison.Ordinal) < 0 &&
                                (line.IndexOf("response_item",StringComparison.Ordinal) < 0 || line.IndexOf("\"user\"",StringComparison.Ordinal) < 0))) continue;
                            Dictionary<string,object> record;
                            try { record = ser.DeserializeObject(line) as Dictionary<string,object>; } catch { continue; }
                            var payload = Val(record,"payload") as Dictionary<string,object>;
                            string body = null;
                            if (Equals(Val(record,"type"),"event_msg") && Equals(Val(payload,"type"),"user_message"))
                                body = Val(payload,"message") as string;
                            else if (Equals(Val(record,"type"),"response_item") && Equals(Val(payload,"type"),"message") && Equals(Val(payload,"role"),"user"))
                            {
                                var contents = Val(payload,"content") as object[];
                                if (contents == null || contents.Length != 1) continue;
                                var item = contents[0] as Dictionary<string,object>;
                                if (Equals(Val(item,"type"),"input_text")) body = Val(item,"text") as string;
                            }
                            if (body != null && body.Replace("\r\n","\n") == expected) return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public static string FindBundledCodexExe()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powershell",
                    "-NoProfile -Command \"(Get-AppxPackage OpenAI.Codex | Select-Object -First 1).InstallLocation\"");
                psi.RedirectStandardOutput = true;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    string outStr = "";
                    p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (!string.IsNullOrWhiteSpace(e.Data) && e.Data.Length < 4096) outStr = e.Data.Trim();
                    };
                    p.BeginOutputReadLine();
                    if (!p.WaitForExit(6000)) { try { p.Kill(); } catch { } return null; }
                    p.WaitForExit(); // Drain the pending output event after the process has exited.
                    if (!string.IsNullOrEmpty(outStr))
                    {
                        string exe = Path.Combine(outStr, "app", "resources", "codex.exe");
                        if (File.Exists(exe)) return exe;
                    }
                }
            }
            catch { }
            return null;
        }

        public static bool OpenThreadDeepLink(string threadId)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("codex://threads/" + threadId);
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch { return false; }
        }

        public static QueueSubmission SendViaUi(ThreadInfo ti, AppConfig cfg, string message, Action<string> log,
                                                 CodexMonitor monitor, ThreadInfo before, Func<ProcessStartInfo, Process> startAuthorized)
        {
            // Legacy "ui" profiles keep working without focusing the user's window,
            // submitting their draft, or trusting a timing-dependent deep link.
            return SendViaCli(null, ti, message, log, startAuthorized);
        }

        private static string QuoteArg(string value)
        {
            // Inverse CommandLineToArgvW quoting, including trailing backslashes.
            value = value ?? "";
            StringBuilder output = new StringBuilder();
            output.Append((char)34);
            int slashes = 0;
            foreach (char ch in value)
            {
                if (ch == (char)92) { slashes++; continue; }
                if (ch == (char)34) output.Append((char)92, slashes * 2 + 1);
                else output.Append((char)92, slashes);
                slashes = 0;
                output.Append(ch);
            }
            output.Append((char)92, slashes * 2);
            return output.Append((char)34).ToString();
        }

        internal static string ThreadHome(ThreadInfo ti)
        {
            if (ti == null || string.IsNullOrEmpty(ti.FilePath)) return null;
            DirectoryInfo dir = new FileInfo(ti.FilePath).Directory;
            while (dir != null)
            {
                if (dir.Name.Equals("sessions", StringComparison.OrdinalIgnoreCase) ||
                    dir.Name.Equals("archived_sessions", StringComparison.OrdinalIgnoreCase))
                    return dir.Parent == null ? null : dir.Parent.FullName;
                dir = dir.Parent;
            }
            return null;
        }

        public static bool IsQueueAvailable(ThreadInfo ti)
        {
            return IsQueueAvailable(ti,ResolveQueueExe());
        }

        internal static bool IsRunningDaemonResponse(string json)
        {
            try
            {
                if (string.IsNullOrEmpty(json) || json.Length>16384) return false;
                var obj=new JavaScriptSerializer {MaxJsonLength=16384}.DeserializeObject(json) as Dictionary<string,object>;
                object status;
                return obj!=null && obj.TryGetValue("status",out status) && string.Equals(status as string,"running",StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static bool IsQueueAvailable(ThreadInfo ti, string exe)
        {
            Guid id;
            if (ti == null || !Guid.TryParse(ti.Id,out id) || string.IsNullOrEmpty(exe) || !File.Exists(exe))
                return false;
            try
            {
                string home = ThreadHome(ti);
                if (string.IsNullOrEmpty(home) || !Directory.Exists(home)) return false;
                var psi = new ProcessStartInfo(exe,"app-server daemon version");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.EnvironmentVariables["CODEX_HOME"] = home;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process proc = Process.Start(psi))
                {
                    if (proc == null) return false;
                    var output=new StringBuilder();
                    bool oversized=false;
                    proc.OutputDataReceived += delegate(object sender,DataReceivedEventArgs e)
                    {
                        if (e.Data==null) return;
                        lock(output) { if(output.Length+e.Data.Length>16384) oversized=true; else output.AppendLine(e.Data); }
                    };
                    proc.ErrorDataReceived += delegate { };
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    if (!proc.WaitForExit(3500)) { try { proc.Kill(); } catch { } return false; }
                    proc.WaitForExit();
                    lock(output) return proc.ExitCode==0 && !oversized && IsRunningDaemonResponse(output.ToString());
                }
            }
            catch { return false; }
        }

        public sealed class DaemonReadyToken
        {
            internal string Exe, Home;
            internal long CheckedAt;
        }

        private static readonly object DaemonStartLock=new object();
        private static readonly Dictionary<string,long> LastDaemonStart=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);

        internal static bool IsDaemonReadyToken(DaemonReadyToken token,string exe,string home,long now)
        {
            return token!=null && !string.IsNullOrEmpty(exe) && !string.IsNullOrEmpty(home) &&
                string.Equals(token.Exe,exe,StringComparison.OrdinalIgnoreCase) && string.Equals(token.Home,home,StringComparison.OrdinalIgnoreCase) &&
                token.CheckedAt<=now && now-token.CheckedAt<=20;
        }

        internal static DaemonReadyToken EnsureQueueReady(ThreadInfo ti,Func<ProcessStartInfo,Process> authorizeStart,Func<bool> authorizeProvision,Action<string> log,DispatchTiming timing=null)
        {
            string exe=ResolveQueueExe(), home=ThreadHome(ti);
            Guid id;
            if (ti==null || !Guid.TryParse(ti.Id,out id) ||
                string.IsNullOrEmpty(home) || !Directory.Exists(home)) return null;
            if(timing!=null)timing.Mark(DispatchPhase.DaemonProbe);
            if (IsQueueAvailable(ti,exe)) return new DaemonReadyToken{Exe=exe,Home=home,CheckedAt=NowEpoch()};
            if (authorizeStart==null || authorizeProvision==null) return null;
            lock(DaemonStartLock)
            {
                long last, now=NowEpoch();
                if (LastDaemonStart.TryGetValue(home,out last) && now-last<60) return null;
                LastDaemonStart[home]=now;
            }
            if (log!=null) log(Loc.T("Запускаем локальную службу Codex…","Starting local Codex daemon…","Запускаємо локальну службу Codex…"));
            // The start callback independently revalidates the current consent and exact draft.
            if(timing!=null)timing.Mark(DispatchPhase.DaemonStart);
            bool denied;
            DaemonReadyToken ready=TryStartDaemon(ti,exe,home,authorizeStart,out denied);
            if (ready!=null || denied) return ready;
            // Discovery is read-only. Actual provisioning and starting have their own guards.
            if(timing!=null)timing.Mark(DispatchPhase.DaemonLookup);
            string complete=DaemonPackage.FindExisting(home);
            if (!string.IsNullOrEmpty(complete))
            {
                if (string.Equals(complete,exe,StringComparison.OrdinalIgnoreCase)) return null;
                return TryStartDaemon(ti,complete,home,authorizeStart,out denied);
            }
            if (DaemonPackage.IsCompleteLayout(exe)) return null;
            if(timing!=null)timing.Mark(DispatchPhase.PackageSetup);
            complete=DaemonPackage.Provision(home,authorizeProvision,log);
            return TryStartDaemon(ti,complete,home,authorizeStart,out denied);
        }

        private static DaemonReadyToken TryStartDaemon(ThreadInfo ti,string exe,string home,Func<ProcessStartInfo,Process> authorizeStart,out bool denied)
        {
            denied=false;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return null;
            try
            {
                var psi=new ProcessStartInfo(exe,"app-server daemon start");
                psi.UseShellExecute=false;psi.CreateNoWindow=true;
                psi.EnvironmentVariables["CODEX_HOME"]=home;
                psi.RedirectStandardOutput=true;psi.RedirectStandardError=true;
                using(Process command=authorizeStart(psi))
                {
                    if (command==null) {denied=true;return null;}
                    command.OutputDataReceived+=delegate{};
                    command.ErrorDataReceived+=delegate{};
                    command.BeginOutputReadLine();command.BeginErrorReadLine();
                    // This is the short-lived start command, not the daemon itself.
                    // Never restart, stop, update or bootstrap a running service.
                    if (!command.WaitForExit(60000)) { try { command.Kill(); } catch {} }
                    else if (command.ExitCode!=0)
                        return IsQueueAvailable(ti,exe)?new DaemonReadyToken{Exe=exe,Home=home,CheckedAt=NowEpoch()}:null;
                }
                // A zero exit by itself is not readiness: verify the exact same profile.
                for (int i=0;i<4;i++)
                {
                    if (IsQueueAvailable(ti,exe)) return new DaemonReadyToken{Exe=exe,Home=home,CheckedAt=NowEpoch()};
                    if (i<3) Thread.Sleep(250);
                }
            }
            catch {}
            return null;
        }

        // Windows command lines are limited to 32,767 UTF-16 code units, including quotes.
        // Keep enough headroom for the executable path and flags; never truncate a draft.
        public static bool IsQueueMessageLengthValid(ThreadInfo ti, string message)
        {
            if (ti == null || string.IsNullOrEmpty(message)) return false;
            return QuoteArg(message).Length + QuoteArg(ti.Cwd).Length < 30000;
        }
        public static QueueSubmission SendViaCli(string codexExe, ThreadInfo ti, string message, Action<string> log,
                                                  Func<ProcessStartInfo, Process> startAuthorized, DaemonReadyToken ready = null)
        {
            if (startAuthorized == null) return QueueSubmission.NotSubmitted;
            if (string.IsNullOrEmpty(codexExe) || !File.Exists(codexExe))
            {
                codexExe = ResolveQueueExe();
                if (string.IsNullOrEmpty(codexExe))
                {
                    if (log != null) log(Loc.T("Не найден codex.exe", "codex.exe not found"));
                    return QueueSubmission.NotSubmitted;
                }
            }
            Guid id;
            if (ti == null || !Guid.TryParse(ti.Id, out id) || string.IsNullOrWhiteSpace(message)) return QueueSubmission.NotSubmitted;
            if (!IsDaemonReadyToken(ready,codexExe,ThreadHome(ti),NowEpoch()) && !IsQueueAvailable(ti,codexExe))
            {
                if (log != null) log(Loc.T("Локальный сервер Codex недоступен. Команда запуска: codex app-server daemon start",
                                          "Local Codex server unavailable. Start it with: codex app-server daemon start"));
                return QueueSubmission.NotSubmitted;
            }
            string args = "queue --thread " + QuoteArg(id.ToString()) + " --message=" + QuoteArg(message) + " --resume";
            if (!string.IsNullOrEmpty(ti.Cwd) && Directory.Exists(ti.Cwd))
                args += " -C " + QuoteArg(ti.Cwd);
            bool launchMayHaveStarted = false;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(codexExe, args);
                string home = ThreadHome(ti);
                if (!string.IsNullOrEmpty(home)) psi.EnvironmentVariables["CODEX_HOME"] = home;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                // This is the last operation before launch. The caller must atomically
                // recheck current consent, selection and draft, and start the process only
                // if those checks pass. Null means known refusal, not failed transport.
                launchMayHaveStarted = true;
                using (Process p = startAuthorized(psi))
                {
                    if (p == null) return QueueSubmission.NotSubmitted;
                    // Drain both streams without retaining transcript text or arbitrary diagnostics.
                    p.OutputDataReceived += delegate { };
                    p.ErrorDataReceived += delegate { };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(25000)) { try { p.Kill(); } catch { } return QueueSubmission.Uncertain; }
                    if (p.ExitCode == 0) return QueueSubmission.Accepted;
                    if (log != null) log("CLI: " + p.ExitCode.ToString(CultureInfo.InvariantCulture));
                    return QueueSubmission.Uncertain;
                }
            }
            catch (Exception ex)
            {
                if (log != null) log("CLI: " + ex.Message);
                return launchMayHaveStarted ? QueueSubmission.Uncertain : QueueSubmission.NotSubmitted;
            }
        }
    }
}
