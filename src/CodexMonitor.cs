using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace CodexTray
{
    public enum ThreadStateKind
    {
        Idle = 0,
        Working = 1,
        Limit5h = 2,
        LongLimit = 3,
        Completed = 4,
        Aborted = 5,
        OldLimit = 6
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
        public string EmptyReason { get; set; } // "", "no_folder", "no_sessions", "no_limits"
        public List<ThreadInfo> Threads { get; set; }
        public float[] Remaining5hHistory { get; set; }
        public float[] Used5hHistory { get; set; }
        public DateTime UpdatedUtc { get; set; }

        public CodexSnapshot()
        {
            Threads = new List<ThreadInfo>();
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
            public string LastAbortedTs;
            public string LastUserMsgTs;
            public string FirstUserText;
            public double? Used5h;
            public long? Reset5h;
            public double? Used7d;
            public long? Reset7d;
            public string PlanType;
            public DateTime? LastRlTs;
        }

        private sealed class MetaCacheEntry
        {
            public string Id;
            public string Cwd;
            public bool IsSubagent;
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

            string cfgHome = (cfg != null && cfg.CodexHomePath != null) ? cfg.CodexHomePath.Trim() : "";
            double rescanSec = _cachedFiles.Count == 0 ? 15.0 : 30.0;
            if (forceRescanFiles || _lastConfiguredHome != cfgHome ||
                (DateTime.UtcNow - _lastListScanUtc).TotalSeconds >= rescanSec)
            {
                _lastListScanUtc = DateTime.UtcNow;
                _lastConfiguredHome = cfgHome;
                _cachedHomes = ResolveCodexHomes(cfg, out _anySessionsDirFound);
                RefreshSessionNamesIfChanged(_cachedHomes);
                _cachedFiles = FindRecentRollouts(_cachedHomes, 60);
            }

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

            for (int i = 0; i < _cachedFiles.Count; i++)
            {
                FileInfo fi = _cachedFiles[i];
                string path = fi.FullName;

                MetaCacheEntry meta = GetMeta(path);
                bool needRl = i < 12;
                if (meta.IsSubagent && !needRl) continue;
                RolloutCacheEntry entry = UpdateRolloutCache(path, needRl || i < 25, fi.LastWriteTimeUtc);

                if (entry.LastRlTs.HasValue && (entry.Used5h.HasValue || entry.Used7d.HasValue))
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
                long? retryEpoch = hitLimit ? ParseRetryEpoch(entry.LastCompleteErrMsg) : null;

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

                snap.Threads.Add(ti);
                if (snap.Threads.Count >= 20) break;
            }

            if (freshUsed5.HasValue || freshUsed7.HasValue)
            {
                snap.HasRateLimits = true;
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

                if (ti.InProgress) ti.State = ThreadStateKind.Working;
                else if (staleLimit) ti.State = ThreadStateKind.OldLimit;
                else if (isLong) ti.State = ThreadStateKind.LongLimit;
                else if (ti.HitLimit) ti.State = ThreadStateKind.Limit5h;
                else if (!string.IsNullOrEmpty(ti.LastCompleteTs) && (string.IsNullOrEmpty(ti.LastAbortedTs) || string.CompareOrdinal(ti.LastCompleteTs, ti.LastAbortedTs) >= 0))
                    ti.State = ThreadStateKind.Completed;
                else if (!string.IsNullOrEmpty(ti.LastAbortedTs)) ti.State = ThreadStateKind.Aborted;
                else ti.State = ThreadStateKind.Idle;

                // Codex sometimes stops at 99% used_percent and emits usage_limit_exceeded without a final 100% rate_limits event.
                if (ti.State == ThreadStateKind.Limit5h && compUtc.HasValue &&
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

            if (freshLimit5hHit && snap.HasRateLimits && snap.Used5hPct < 100.0)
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

            snap.Remaining5hHistory = _remHistory.ToArray();
            snap.Used5hHistory = _usedHistory.ToArray();

            snap.EffectiveResetEpoch = selLimitReset.HasValue ? selLimitReset : snap.Reset5hEpoch;
            if (!snap.HasRateLimits)
                snap.EmptyReason = _cachedFiles.Count == 0 ? (_anySessionsDirFound ? "no_sessions" : "no_folder") : "no_limits";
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

        private List<FileInfo> FindRecentRollouts(List<string> homes, int limit)
        {
            List<FileInfo> list = new List<FileInfo>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (homes == null) return list;
            for (int h = 0; h < homes.Count; h++)
            {
                string[] subDirs = {
                    Path.Combine(homes[h], "sessions"),
                    Path.Combine(homes[h], "archived_sessions")
                };
                for (int s = 0; s < subDirs.Length; s++)
                {
                    if (!Directory.Exists(subDirs[s])) continue;
                    try
                    {
                        string[] files = Directory.GetFiles(subDirs[s], "*.jsonl", SearchOption.AllDirectories);
                        for (int i = 0; i < files.Length; i++)
                        {
                            string fp = files[i];
                            if (string.Equals(Path.GetFileName(fp), "session_index.jsonl", StringComparison.OrdinalIgnoreCase))
                                continue;
                            if (!seen.Add(fp)) continue;
                            try { list.Add(new FileInfo(fp)); } catch { }
                        }
                    }
                    catch { }
                }
            }
            list.Sort(delegate(FileInfo a, FileInfo b) { return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc); });
            if (list.Count > limit) list.RemoveRange(limit, list.Count - limit);
            return list;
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
                        if (obj != null && obj.ContainsKey("payload"))
                        {
                            Dictionary<string, object> pl = obj["payload"] as Dictionary<string, object>;
                            if (pl != null)
                            {
                                if (pl.ContainsKey("id") && pl["id"] != null)
                                    entry.Id = Convert.ToString(pl["id"]);
                                if (pl.ContainsKey("cwd") && pl["cwd"] != null)
                                    entry.Cwd = Convert.ToString(pl["cwd"]);
                                if (pl.ContainsKey("source") && pl["source"] is Dictionary<string, object>)
                                {
                                    Dictionary<string, object> src = (Dictionary<string, object>)pl["source"];
                                    if (src.ContainsKey("subagent")) entry.IsSubagent = true;
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            _metaCache[path] = entry;
            return entry;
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

                if (pl.ContainsKey("rate_limits") && pl["rate_limits"] is Dictionary<string, object>)
                {
                    Dictionary<string, object> rl = (Dictionary<string, object>)pl["rate_limits"];
                    DateTime? rlDt = ParseIsoUtc(ts);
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
                        if (pl.ContainsKey("error") && pl["error"] is Dictionary<string, object>)
                        {
                            Dictionary<string, object> err = (Dictionary<string, object>)pl["error"];
                            if (err.ContainsKey("codex_error_info") && err["codex_error_info"] != null)
                                entry.LastCompleteErrCode = Convert.ToString(err["codex_error_info"]);
                            if (err.ContainsKey("message") && err["message"] != null)
                                entry.LastCompleteErrMsg = Convert.ToString(err["message"]);
                        }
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
                    string outStr = p.StandardOutput.ReadToEnd().Trim();
                    p.WaitForExit(6000);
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

        public static bool SendViaUi(ThreadInfo ti, AppConfig cfg, string message, Action<string> log, CodexMonitor monitor, ThreadInfo before)
        {
            IntPtr prevFg = Interop.GetForegroundWindow();
            Interop.POINT oldCursor;
            bool hasCursor = Interop.GetCursorPos(out oldCursor);

            IntPtr existingHwnd = Interop.FindCodexDesktopWindow();
            bool wasClosed = (existingHwnd == IntPtr.Zero);
            bool wasMinimized = (!wasClosed && Interop.IsIconic(existingHwnd));
            IntPtr hwnd = IntPtr.Zero;

            try
            {
                if (!OpenThreadDeepLink(ti.Id))
                {
                    if (log != null) log(Loc.T("codex:// не открылся", "codex:// failed"));
                }

                long waitDeadline = NowEpoch() + (wasClosed ? 25 : 8);
                if (wasClosed && log != null)
                    log(Loc.T("Codex закрыт — тихо запускаю…", "Codex closed — launching quietly…"));

                while (NowEpoch() < waitDeadline)
                {
                    Thread.Sleep(wasClosed ? 800 : 450);
                    hwnd = Interop.FindCodexDesktopWindow();
                    if (hwnd != IntPtr.Zero) break;
                }

                if (hwnd == IntPtr.Zero)
                {
                    if (log != null) log(Loc.T("Окно Codex не открылось за 25с", "Codex window did not open in 25s"));
                    return false;
                }

                // Short settle so Chromium renders the target thread before pasting
                Thread.Sleep(wasClosed ? 3600 : (wasMinimized ? 900 : 1100));

                if (!Interop.FocusWindow(hwnd))
                {
                    if (log != null) log(Loc.T("Нет фокуса на Codex — отмена", "Failed to focus Codex — cancelled"));
                    return false;
                }
                Interop.RECT r;
                Interop.GetWindowRect(hwnd, out r);
                if (r.Width < 300 || r.Height < 300)
                {
                    if (log != null) log(Loc.T("Неверный размер окна Codex — отмена", "Invalid Codex window size — cancelled"));
                    return false;
                }
                int x, y;
                Interop.DetectComposerPoint(hwnd, out x, out y);
                Interop.ClickScreen(x, y);
                Thread.Sleep(220);
                if (Interop.GetForegroundWindow() != hwnd)
                {
                    if (log != null) log(Loc.T("Фокус ушёл с Codex — отмена", "Focus lost — cancelled"));
                    return false;
                }

                // Safe Enter-first flow: never clicks the bottom-right button (where Codex puts Voice Chat when empty!).
                // If a draft/screenshots are already in the composer, Enter sends them untouched without duplicating text.
                if (monitor != null && before != null)
                {
                    Interop.SendEnterOnly(hwnd);
                    string prevStarted = before.LastStartedTs;
                    string prevUserMsg = before.LastUserMsgTs;
                    for (int k = 0; k < 8; k++)
                    {
                        Thread.Sleep(500);
                        ThreadInfo after = monitor.RefreshSingleThread(ti);
                        bool gotStarted = !string.IsNullOrEmpty(after.LastStartedTs) && after.LastStartedTs != prevStarted;
                        bool gotUserMsg = !string.IsNullOrEmpty(after.LastUserMsgTs) && after.LastUserMsgTs != prevUserMsg;
                        if (gotStarted || gotUserMsg)
                        {
                            if (log != null) log(Loc.T("✔ Черновик отправлен без дублирования", "✔ Draft sent without duplicating text"));
                            Thread.Sleep(250);
                            return true;
                        }
                    }
                    if (Interop.GetForegroundWindow() != hwnd)
                    {
                        if (log != null) log(Loc.T("Фокус ушёл с Codex — отмена", "Focus lost — cancelled"));
                        return false;
                    }
                }

                bool sent = Interop.SendPasteAndEnter(message, hwnd);
                // Brief flush so Chromium submits the message before we minimize Codex back
                if (sent) Thread.Sleep(350);
                return sent;
            }
            finally
            {
                // Always restore user cursor, minimize Codex back if it was minimized/closed, and restore active window
                if (hasCursor)
                    Interop.SetCursorPos(oldCursor.X, oldCursor.Y);
                if (hwnd != IntPtr.Zero && (wasMinimized || wasClosed))
                    Interop.ShowWindow(hwnd, Interop.SW_MINIMIZE);
                if (prevFg != IntPtr.Zero && prevFg != hwnd && Interop.IsWindow(prevFg))
                    Interop.SetForegroundWindow(prevFg);
            }
        }

        public static bool SendViaCli(string codexExe, ThreadInfo ti, string message, Action<string> log)
        {
            if (string.IsNullOrEmpty(codexExe) || !File.Exists(codexExe))
            {
                codexExe = FindBundledCodexExe();
                if (string.IsNullOrEmpty(codexExe))
                {
                    if (log != null) log(Loc.T("Не найден codex.exe", "codex.exe not found"));
                    return false;
                }
            }
            string args = "queue --thread \"" + ti.Id + "\" --message \"" + message.Replace("\"", "\\\"") + "\" --resume";
            if (!string.IsNullOrEmpty(ti.Cwd) && Directory.Exists(ti.Cwd))
                args += " -C \"" + ti.Cwd + "\"";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(codexExe, args);
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    if (!p.WaitForExit(25000)) { try { p.Kill(); } catch { } return false; }
                    if (p.ExitCode == 0) return true;
                    string err = (p.StandardError.ReadToEnd() + " " + p.StandardOutput.ReadToEnd()).Trim();
                    if (log != null && err.Length > 0) log("CLI: " + (err.Length > 70 ? err.Substring(0, 70) : err));
                    return false;
                }
            }
            catch (Exception ex)
            {
                if (log != null) log("CLI: " + ex.Message);
                return false;
            }
        }
    }
}
