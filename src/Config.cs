using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace CodexTray
{
    public enum WidgetLayoutMode
    {
        Stacked = 0,
        Horizontal = 1,
        Compact = 2
    }

    public sealed class SentRecord
    {
        public long ResetEpoch { get; set; }
        public string CompleteTs { get; set; }
        public string PendingText { get; set; }
        public bool PendingExistingDraft { get; set; }
        public long PendingOffset { get; set; }
        public bool? PendingPerChat { get; set; }
        public bool HasPending { get { return PendingExistingDraft || !string.IsNullOrEmpty(PendingText); } }
    }

    public sealed class BudgetStopRecord
    {
        public string TurnId { get; set; }
        public string StartedTs { get; set; }
        public string UserTs { get; set; }
        public long ResetEpoch { get; set; }
    }

    public sealed class AppConfig
    {
        public string Layout { get; set; }
        public string DockSide { get; set; } // "left" or "tray"
        public int IntervalMs { get; set; }
        public int GapPx { get; set; }
        public bool HideInFullscreen { get; set; }
        public bool ShowLabels { get; set; }
        public bool ShowUsedQuota { get; set; }
        public string PillStyle { get; set; } // transparent, subtle, dark, light, custom
        public string PillCustomColor { get; set; }
        public int PillCustomOpacity { get; set; }
        public bool PillShowBorder { get; set; }
        public string Language { get; set; } // auto, ru, en
        public int HistorySize { get; set; }

        // Codex auto-continue settings
        public List<string> SelectedThreadIds { get; set; }
        // A common message is a one-shot template, NOT a global send flag:
        // one successful destination must not consume a sibling's draft.
        private readonly object _messageLock = new object();
        private string _commonMessage = "";
        private readonly Dictionary<string, string> _threadMessages = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly HashSet<string> _confirmedCommon = new HashSet<string>(StringComparer.Ordinal);
        private volatile bool _allowCredits;
        private volatile bool _usePerChatMessages;
        public bool UsePerChatMessages { get { return _usePerChatMessages; } set { _usePerChatMessages = value; } }
        public bool AllowCredits { get { return _allowCredits; } set { _allowCredits = value; } }
        // Off-screen previews must never persist synthetic settings into the user's config.
        internal bool MemoryOnly { get; set; }
        public string Message { get { return GetCommonMessage(); } set { SetCommonMessage(value); } }
        private static string DefaultMessage { get { return Loc.T("продолжи", "continue"); } }

        private bool AllSelectedConfirmed()
        {
            List<string> selected = SelectedThreadIds;
            if (selected == null || selected.Count == 0) return false;
            string[] ids = selected.ToArray();
            for (int i = 0; i < ids.Length; i++)
                if (!_confirmedCommon.Contains(ids[i])) return false;
            return ids.Length > 0;
        }

        public string GetCommonMessage()
        {
            lock (_messageLock)
                return _commonMessage.Length == 0 || AllSelectedConfirmed() ? DefaultMessage : _commonMessage;
        }

        public void SetCommonMessage(string message)
        {
            lock (_messageLock)
            {
                string text = (message ?? "").Trim();
                if (text == DefaultMessage) text = "";
                if (_commonMessage == text) return;
                _commonMessage = text;
                _confirmedCommon.Clear();
            }
        }

        public string GetThreadMessageOverride(string threadId)
        {
            lock (_messageLock)
            {
                string value;
                return threadId != null && _threadMessages.TryGetValue(threadId, out value) ? value : null;
            }
        }

        public void SetThreadMessage(string threadId, string message)
        {
            if (string.IsNullOrWhiteSpace(threadId)) return;
            lock (_messageLock)
            {
                string text = (message ?? "").Trim();
                if (text.Length == 0) _threadMessages.Remove(threadId);
                else _threadMessages[threadId] = text;
            }
        }

        public string GetMessageForThread(string threadId)
        {
            lock (_messageLock)
            {
                string value;
                if (threadId == null) return DefaultMessage;
                if (UsePerChatMessages) return _threadMessages.TryGetValue(threadId, out value) ? value : DefaultMessage;
                return _commonMessage.Length > 0 && !_confirmedCommon.Contains(threadId) ? _commonMessage : DefaultMessage;
            }
        }

        public void MarkMessageConfirmed(string threadId, string sentMessage)
        {
            MarkMessageConfirmed(threadId, sentMessage, UsePerChatMessages);
        }

        public void MarkMessageConfirmed(string threadId, string sentMessage, bool perChat)
        {
            if (string.IsNullOrWhiteSpace(threadId) || string.IsNullOrWhiteSpace(sentMessage)) return;
            lock (_messageLock)
            {
                // The selected mode can change while an earlier send is in flight.
                // Consume only the source actually dispatched, never a hidden or edited draft.
                if (perChat)
                {
                    string saved;
                    if (_threadMessages.TryGetValue(threadId, out saved) &&
                        string.Equals(saved, sentMessage, StringComparison.Ordinal)) _threadMessages.Remove(threadId);
                    return;
                }
                if (_commonMessage.Length == 0 || !string.Equals(_commonMessage, sentMessage, StringComparison.Ordinal)) return;
                _confirmedCommon.Add(threadId);
                if (!AllSelectedConfirmed()) return;
                _commonMessage = "";
                _confirmedCommon.Clear();
            }
        }
        public int BufferSec { get; set; }
        public bool AutoEnabled { get; set; }
        public bool OnlyOnLimit { get; set; }
        public string SendMethod { get; set; } // "ui" or "cli"
        public string CodexHomePath { get; set; } // "" = auto-detect
        public int OffsetFromRight { get; set; }
        public int OffsetFromBottom { get; set; }
        public bool Calibrated { get; set; }
        public Dictionary<string, SentRecord> SentHistory { get; set; }
        public Dictionary<string, BudgetStopRecord> BudgetStops { get; set; }

        public AppConfig()
        {
            Layout = "horizontal";
            DockSide = "tray";
            IntervalMs = 2000;
            GapPx = 4;
            HideInFullscreen = true;
            ShowLabels = true;
            PillStyle = "transparent";
            PillCustomColor = "#1A1B24";
            PillCustomOpacity = 78;
            PillShowBorder = false;
            Language = "auto";
            HistorySize = 60;

            SelectedThreadIds = new List<string>();
            BufferSec = 60;
            AutoEnabled = true;
            OnlyOnLimit = false;
            SendMethod = "ui";
            CodexHomePath = "";
            OffsetFromRight = 360;
            OffsetFromBottom = 89;
            Calibrated = false;
            SentHistory = new Dictionary<string, SentRecord>();
            BudgetStops = new Dictionary<string, BudgetStopRecord>();
        }

        public string GetEffectivePillStyle()
        {
            string s = (PillStyle ?? "subtle").ToLowerInvariant();
            if (s == "transparent" || s == "subtle" || s == "dark" || s == "light" || s == "custom")
                return s;
            return "subtle";
        }

        public bool IsDockLeft()
        {
            return !string.Equals(DockSide, "tray", StringComparison.OrdinalIgnoreCase);
        }

        public WidgetLayoutMode GetLayoutMode()
        {
            string l = (Layout ?? "horizontal").ToLowerInvariant();
            if (l == "stacked") return WidgetLayoutMode.Stacked;
            if (l == "compact") return WidgetLayoutMode.Compact;
            return WidgetLayoutMode.Horizontal;
        }

        public void SetLayoutMode(WidgetLayoutMode mode)
        {
            if (mode == WidgetLayoutMode.Stacked) Layout = "stacked";
            else if (mode == WidgetLayoutMode.Compact) Layout = "compact";
            else Layout = "horizontal";
        }

        public static bool TryParseHexRgb(string hex, out Color color)
        {
            color = Color.FromRgb(0x1A, 0x1B, 0x24);
            if (string.IsNullOrWhiteSpace(hex)) return false;
            string s = hex.Trim().TrimStart('#');
            if (s.Length != 6) return false;
            byte r, g, b;
            if (!byte.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)) return false;
            if (!byte.TryParse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)) return false;
            if (!byte.TryParse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b)) return false;
            color = Color.FromRgb(r, g, b);
            return true;
        }

        public static string GetConfigPath()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "CodexTray");
            return Path.Combine(dir, "config.json");
        }

        public static AppConfig Load()
        {
            return LoadFrom(GetConfigPath());
        }

        internal static AppConfig LoadFrom(string path)
        {
            AppConfig cfg = new AppConfig();
            try
            {
                if (!File.Exists(path)) return cfg;
                string json = File.ReadAllText(path, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> dict = ser.Deserialize<Dictionary<string, object>>(json);
                if (dict == null) return cfg;

                if (HasStr(dict, "Layout")) cfg.Layout = Convert.ToString(dict["Layout"]);
                if (HasStr(dict, "DockSide")) cfg.DockSide = Convert.ToString(dict["DockSide"]);
                if (dict.ContainsKey("IntervalMs") && dict["IntervalMs"] != null)
                    cfg.IntervalMs = Clamp(Convert.ToInt32(dict["IntervalMs"]), 1000, 10000);
                if (dict.ContainsKey("GapPx") && dict["GapPx"] != null)
                    cfg.GapPx = Clamp(Convert.ToInt32(dict["GapPx"]), -40, 400);
                if (dict.ContainsKey("HideInFullscreen") && dict["HideInFullscreen"] != null)
                    cfg.HideInFullscreen = Convert.ToBoolean(dict["HideInFullscreen"]);
                if (dict.ContainsKey("ShowLabels") && dict["ShowLabels"] != null)
                    cfg.ShowLabels = Convert.ToBoolean(dict["ShowLabels"]);
                if (dict.ContainsKey("ShowUsedQuota") && dict["ShowUsedQuota"] is bool) cfg.ShowUsedQuota = (bool)dict["ShowUsedQuota"];
                if (HasStr(dict, "PillStyle")) cfg.PillStyle = Convert.ToString(dict["PillStyle"]);
                if (HasStr(dict, "PillCustomColor")) cfg.PillCustomColor = Convert.ToString(dict["PillCustomColor"]);
                if (dict.ContainsKey("PillCustomOpacity") && dict["PillCustomOpacity"] != null)
                    cfg.PillCustomOpacity = Clamp(Convert.ToInt32(dict["PillCustomOpacity"]), 0, 100);
                if (dict.ContainsKey("PillShowBorder") && dict["PillShowBorder"] != null)
                    cfg.PillShowBorder = Convert.ToBoolean(dict["PillShowBorder"]);
                if (HasStr(dict, "Language")) cfg.Language = Convert.ToString(dict["Language"]);
                if (dict.ContainsKey("HistorySize") && dict["HistorySize"] != null)
                    cfg.HistorySize = Clamp(Convert.ToInt32(dict["HistorySize"]), 20, 180);

                if (dict.ContainsKey("SelectedThreadIds") && dict["SelectedThreadIds"] != null)
                {
                    System.Collections.IList arr = dict["SelectedThreadIds"] as System.Collections.IList;
                    if (arr != null)
                    {
                        cfg.SelectedThreadIds = new List<string>();
                        foreach (object item in arr)
                        {
                            string s = Convert.ToString(item);
                            if (!string.IsNullOrEmpty(s) && !cfg.SelectedThreadIds.Contains(s))
                                cfg.SelectedThreadIds.Add(s);
                        }
                    }
                }
                if (dict.ContainsKey("CommonMessage"))
                    cfg._commonMessage = (dict["CommonMessage"] as string ?? "").Trim();
                else if (HasStr(dict, "Message"))
                {
                    // Legacy releases stored the language-dependent default as literal text.
                    string old = Convert.ToString(dict["Message"]).Trim();
                    if (old != "продолжай" && old != "continue") cfg._commonMessage = old;
                }
                object field;
                if (dict.TryGetValue("ThreadMessages", out field))
                {
                    Dictionary<string, object> drafts = field as Dictionary<string, object>;
                    if (drafts != null)
                        foreach (KeyValuePair<string, object> draft in drafts)
                            cfg.SetThreadMessage(draft.Key, draft.Value as string);
                }
                if (dict.TryGetValue("ConfirmedCommon", out field) && cfg._commonMessage.Length > 0)
                {
                    System.Collections.IList confirmed = field as System.Collections.IList;
                    if (confirmed != null)
                        foreach (object id in confirmed)
                            if (id is string && !string.IsNullOrEmpty((string)id)) cfg._confirmedCommon.Add((string)id);
                }
                cfg.AllowCredits = dict.TryGetValue("AllowCredits", out field) && field is bool && (bool)field;
                cfg.UsePerChatMessages = dict.TryGetValue("UsePerChatMessages", out field) ? (field is bool && (bool)field) : cfg._threadMessages.Count > 0;
                if (dict.ContainsKey("BufferSec") && dict["BufferSec"] != null)
                    cfg.BufferSec = Clamp(Convert.ToInt32(dict["BufferSec"]), 5, 600);
                if (dict.ContainsKey("AutoEnabled") && dict["AutoEnabled"] != null)
                    cfg.AutoEnabled = Convert.ToBoolean(dict["AutoEnabled"]);
                if (dict.ContainsKey("OnlyOnLimit") && dict["OnlyOnLimit"] != null)
                    cfg.OnlyOnLimit = Convert.ToBoolean(dict["OnlyOnLimit"]);
                else cfg.OnlyOnLimit = true; // preserve historical semantics for existing configs without this field
                if (HasStr(dict, "SendMethod"))
                {
                    string m = Convert.ToString(dict["SendMethod"]).ToLowerInvariant();
                    cfg.SendMethod = (m == "cli") ? "cli" : "ui";
                }
                if (dict.ContainsKey("CodexHomePath") && dict["CodexHomePath"] != null)
                    cfg.CodexHomePath = Convert.ToString(dict["CodexHomePath"]).Trim();
                if (dict.ContainsKey("OffsetFromRight") && dict["OffsetFromRight"] != null)
                    cfg.OffsetFromRight = Clamp(Convert.ToInt32(dict["OffsetFromRight"]), 20, 2000);
                if (dict.ContainsKey("OffsetFromBottom") && dict["OffsetFromBottom"] != null)
                    cfg.OffsetFromBottom = Clamp(Convert.ToInt32(dict["OffsetFromBottom"]), 15, 800);
                if (dict.ContainsKey("Calibrated") && dict["Calibrated"] != null)
                    cfg.Calibrated = Convert.ToBoolean(dict["Calibrated"]);

                if (dict.ContainsKey("SentHistory") && dict["SentHistory"] != null)
                {
                    Dictionary<string, object> sh = dict["SentHistory"] as Dictionary<string, object>;
                    if (sh != null)
                    {
                        cfg.SentHistory = new Dictionary<string, SentRecord>();
                        foreach (KeyValuePair<string, object> kv in sh)
                        {
                            Dictionary<string, object> rv = kv.Value as Dictionary<string, object>;
                            if (rv == null) continue;
                            SentRecord rec = new SentRecord();
                            if (rv.ContainsKey("ResetEpoch") && rv["ResetEpoch"] != null)
                                rec.ResetEpoch = Convert.ToInt64(rv["ResetEpoch"]);
                            if (rv.ContainsKey("CompleteTs") && rv["CompleteTs"] != null)
                                rec.CompleteTs = Convert.ToString(rv["CompleteTs"]);
                            if (rv.ContainsKey("PendingText")) rec.PendingText = rv["PendingText"] as string;
                            if (rv.ContainsKey("PendingExistingDraft") && rv["PendingExistingDraft"] is bool) rec.PendingExistingDraft = (bool)rv["PendingExistingDraft"];
                            if (rv.ContainsKey("PendingPerChat") && rv["PendingPerChat"] is bool) rec.PendingPerChat = (bool)rv["PendingPerChat"];
                            if (rv.ContainsKey("PendingOffset") && rv["PendingOffset"] != null)
                                rec.PendingOffset = Convert.ToInt64(rv["PendingOffset"]);
                            cfg.SentHistory[kv.Key] = rec;
                        }
                    }
                }
                object bs;
                if (dict.TryGetValue("BudgetStops", out bs) && bs is Dictionary<string, object>)
                {
                    foreach (var kv in (Dictionary<string, object>)bs)
                    {
                        Guid thread, turn;
                        var rv = kv.Value as Dictionary<string, object>;
                        object id, started, user, reset;
                        if (!Guid.TryParse(kv.Key,out thread) || rv == null || !rv.TryGetValue("TurnId",out id) ||
                            !Guid.TryParse(id as string,out turn) || !rv.TryGetValue("StartedTs",out started) ||
                            !rv.TryGetValue("UserTs",out user) || !rv.TryGetValue("ResetEpoch",out reset)) continue;
                        long epoch;
                        if (!long.TryParse(Convert.ToString(reset,CultureInfo.InvariantCulture),out epoch)) continue;
                        cfg.BudgetStops[kv.Key] = new BudgetStopRecord { TurnId=turn.ToString(), StartedTs=started as string,
                            UserTs=user as string, ResetEpoch=epoch };
                    }
                }
            }
            catch
            {
            }
            return cfg;
        }

        private static readonly object _saveLock = new object();

        public void Save()
        {
            TrySave();
        }

        // Sending must fail closed if an in-flight reservation cannot be saved.
        public bool TrySave()
        {
            if (MemoryOnly) return true;
            return SaveTo(GetConfigPath());
        }

        internal bool SaveTo(string path)
        {
            lock (_saveLock)
            {
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        Directory.CreateDirectory(dir);

                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> dict = new Dictionary<string, object>();
                    dict["Layout"] = Layout;
                    dict["DockSide"] = DockSide;
                    dict["IntervalMs"] = IntervalMs;
                    dict["GapPx"] = GapPx;
                    dict["HideInFullscreen"] = HideInFullscreen;
                    dict["ShowLabels"] = ShowLabels;
                    dict["ShowUsedQuota"] = ShowUsedQuota;
                    dict["PillStyle"] = GetEffectivePillStyle();
                    dict["PillCustomColor"] = PillCustomColor ?? "#1A1B24";
                    dict["PillCustomOpacity"] = PillCustomOpacity;
                    dict["PillShowBorder"] = PillShowBorder;
                    dict["Language"] = Language ?? "auto";
                    dict["HistorySize"] = HistorySize;
                    dict["SelectedThreadIds"] = SelectedThreadIds != null ? new List<string>(SelectedThreadIds) : new List<string>();
                    lock (_messageLock)
                    {
                        dict["Message"] = GetCommonMessage(); // older binaries can still read this file
                        dict["CommonMessage"] = _commonMessage;
                        dict["ThreadMessages"] = new Dictionary<string, string>(_threadMessages);
                        dict["ConfirmedCommon"] = new List<string>(_confirmedCommon);
                        dict["AllowCredits"] = AllowCredits;
                        dict["UsePerChatMessages"] = UsePerChatMessages;
                    }
                    dict["BufferSec"] = BufferSec;
                    dict["AutoEnabled"] = AutoEnabled;
                    dict["OnlyOnLimit"] = OnlyOnLimit;
                    dict["SendMethod"] = SendMethod ?? "ui";
                    dict["CodexHomePath"] = CodexHomePath ?? "";
                    dict["OffsetFromRight"] = OffsetFromRight;
                    dict["OffsetFromBottom"] = OffsetFromBottom;
                    dict["Calibrated"] = Calibrated;

                    Dictionary<string, object> sh = new Dictionary<string, object>();
                    if (SentHistory != null)
                    {
                        foreach (KeyValuePair<string, SentRecord> kv in new Dictionary<string, SentRecord>(SentHistory))
                        {
                            Dictionary<string, object> r = new Dictionary<string, object>();
                            r["ResetEpoch"] = kv.Value.ResetEpoch;
                            r["CompleteTs"] = kv.Value.CompleteTs;
                            if (kv.Value.HasPending)
                            {
                                if (kv.Value.PendingExistingDraft) r["PendingExistingDraft"] = true;
                                else r["PendingText"] = kv.Value.PendingText;
                                r["PendingOffset"] = kv.Value.PendingOffset;
                                if (kv.Value.PendingPerChat.HasValue) r["PendingPerChat"] = kv.Value.PendingPerChat.Value;
                            }
                            sh[kv.Key] = r;
                        }
                    }
                    dict["SentHistory"] = sh;
                    dict["BudgetStops"] = BudgetStops;

                    string raw = ser.Serialize(dict);
                    string tmp = path + ".tmp";
                    File.WriteAllText(tmp, PrettyPrintJson(raw), new UTF8Encoding(false));
                    if (File.Exists(path)) File.Replace(tmp, path, null);
                    else File.Move(tmp, path);
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        private static bool HasStr(Dictionary<string, object> dict, string key)
        {
            return dict.ContainsKey(key) && dict[key] != null && Convert.ToString(dict[key]).Length > 0;
        }

        private static int Clamp(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static string PrettyPrintJson(string json)
        {
            StringBuilder sb = new StringBuilder();
            bool inQuotes = false;
            bool escaped = false;
            int indent = 0;
            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (escaped) { sb.Append(ch); escaped = false; continue; }
                if (ch == '\\' && inQuotes) { sb.Append(ch); escaped = true; continue; }
                if (ch == '"') { inQuotes = !inQuotes; sb.Append(ch); continue; }
                if (inQuotes) { sb.Append(ch); continue; }
                if (ch == '{' || ch == '[')
                {
                    sb.Append(ch);
                    sb.AppendLine();
                    indent++;
                    sb.Append(new string(' ', indent * 2));
                }
                else if (ch == '}' || ch == ']')
                {
                    sb.AppendLine();
                    indent = Math.Max(0, indent - 1);
                    sb.Append(new string(' ', indent * 2));
                    sb.Append(ch);
                }
                else if (ch == ',')
                {
                    sb.Append(ch);
                    sb.AppendLine();
                    sb.Append(new string(' ', indent * 2));
                }
                else if (ch == ':')
                {
                    sb.Append(": ");
                }
                else
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }
    }
}
