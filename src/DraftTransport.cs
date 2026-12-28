using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace CodexTray
{
    internal enum DraftState { Unknown, Empty, Occupied }

    internal sealed class DraftTarget : IDisposable
    {
        internal DraftState State;
        internal string ThreadId, Database, Owner, Alias;
        internal IntPtr Window, PreviousWindow;
        internal bool WasMinimized, RouteChanged, WindowTouched, HasOriginalPlacement;
        internal DraftTransport.WindowPlacement OriginalPlacement;
        internal uint OriginalProcessId;
        internal uint InputStamp;
        internal string Title;
        public void Dispose() { DraftTransport.RestoreWindow(this); }
    }

    // The app-server protocol sends explicit input; it cannot submit or inspect the desktop
    // composer's existing draft. Use its own read-only route/draft metadata and a positively
    // identified accessibility Send control. Never paste, simulate Enter or click coordinates.
    internal static class DraftTransport
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct LastInput { public uint Size, Tick; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct WindowPoint { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct WindowRect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct WindowPlacement
        {
            public uint Length, Flags, ShowCommand;
            public WindowPoint MinPosition, MaxPosition;
            public WindowRect NormalPosition;
        }
        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput input);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr window, ref WindowPlacement placement);
        [DllImport("user32.dll")] private static extern bool SetWindowPlacement(IntPtr window, ref WindowPlacement placement);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);

        private static bool TryPlacement(IntPtr window, out WindowPlacement placement)
        {
            placement = new WindowPlacement { Length = (uint)Marshal.SizeOf(typeof(WindowPlacement)) };
            return window != IntPtr.Zero && GetWindowPlacement(window, ref placement);
        }

        private static bool TryInputStamp(out uint stamp)
        {
            LastInput input = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
            bool success = GetLastInputInfo(ref input);
            stamp = input.Tick;
            return success;
        }

        private static bool InputUnchanged(DraftTarget target)
        {
            uint stamp;
            return TryInputStamp(out stamp) && stamp == target.InputStamp;
        }

        private static bool IdleSince(uint stamp, int milliseconds)
        {
            return unchecked((uint)Environment.TickCount - stamp) >= (uint)milliseconds;
        }

        private static JavaScriptSerializer Serializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = 256 * 1024 };
        }

        private static string Route(string routeJson)
        {
            try
            {
                object parsed = Serializer().DeserializeObject(routeJson ?? "null");
                var obj = parsed as Dictionary<string, object>;
                object value;
                return obj != null && obj.TryGetValue("route", out value) ? value as string : parsed as string;
            }
            catch { return null; }
        }

        private static bool IsThreadAlias(string alias, string threadId)
        {
            if (string.IsNullOrEmpty(alias)) return false;
            Guid guid;
            if (alias.StartsWith("client-new-thread:", StringComparison.Ordinal))
                return Guid.TryParseExact(alias.Substring("client-new-thread:".Length), "D", out guid);
            if (alias.StartsWith("local:", StringComparison.Ordinal))
                return string.Equals(alias.Substring(6), threadId, StringComparison.OrdinalIgnoreCase);
            return string.Equals(alias, threadId, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool RouteMatches(string routeJson, string threadId, string clientAlias)
        {
            Guid id;
            if (!Guid.TryParseExact(threadId, "D", out id)) return false;
            string route = Route(routeJson);
            if (string.IsNullOrEmpty(route) || !route.StartsWith("/local/", StringComparison.Ordinal) ||
                route.IndexOfAny(new[] {'?', '#', '\\'}) >= 0) return false;
            try
            {
                string part = Uri.UnescapeDataString(route.Substring(7));
                return part.IndexOfAny(new[] {'/', '\\', '?', '#'}) < 0 && IsThreadAlias(part, threadId) &&
                    (string.Equals(part, threadId, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(part, "local:" + threadId, StringComparison.OrdinalIgnoreCase) ||
                     (!string.IsNullOrEmpty(clientAlias) && string.Equals(part, clientAlias, StringComparison.OrdinalIgnoreCase)));
            }
            catch { return false; }
        }

        private static readonly string[] SendNames = {
            "Send", "Send message", "Send prompt", "Submit", "Submit message", "Submit prompt",
            "Отправить", "Отправить сообщение", "Отправить запрос", "Надіслати", "Надіслати повідомлення", "Надіслати запит",
            "Enviar", "Enviar mensaje", "Enviar mensagem", "Enviar solicitud", "Senden", "Nachricht senden", "Anfrage senden",
            "Envoyer", "Envoyer le message", "Envoyer un message", "Envoyer la demande"
        };

        private static bool IsSend(AutomationElement element)
        {
            if (element.Current.ControlType != ControlType.Button || element.Current.IsOffscreen ||
                (element.Current.ClassName ?? "").IndexOf("size-token-button-composer", StringComparison.Ordinal) < 0) return false;
            foreach (string name in SendNames)
                if (string.Equals(element.Current.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static IntPtr UniqueWindow()
        {
            bool ambiguous;
            return UniqueWindow(out ambiguous);
        }

        private static IntPtr UniqueWindow(out bool ambiguous)
        {
            ambiguous = false;
            try
            {
                var root = AutomationElement.RootElement;
                var windows = root.FindAll(TreeScope.Children, new AndCondition(
                    new PropertyCondition(AutomationElement.NameProperty, "ChatGPT"),
                    new PropertyCondition(AutomationElement.ClassNameProperty, "Chrome_WidgetWin_1")));
                IntPtr result = IntPtr.Zero;
                foreach (AutomationElement win in windows)
                {
                    using (Process p = Process.GetProcessById(win.Current.ProcessId))
                    {
                        string path = p.MainModule.FileName;
                        if (!string.Equals(Path.GetFileName(path), "ChatGPT.exe", StringComparison.OrdinalIgnoreCase) ||
                            path.IndexOf("\\WindowsApps\\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        if (result != IntPtr.Zero) { ambiguous = true; return IntPtr.Zero; }
                        result = new IntPtr(win.Current.NativeWindowHandle);
                    }
                }
                return result;
            }
            catch { ambiguous = true; return IntPtr.Zero; }
        }

        private static bool HasSingleAppWindow(IntPtr window)
        {
            return window != IntPtr.Zero && window == UniqueWindow() && Interop.GetForegroundWindow() == window && !Interop.IsIconic(window);
        }

        private static bool ConfirmBlank(AutomationElement edit)
        {
            // Compare a bounded range, rather than retrieve/store/log the full prompt text.
            object pattern;
            if (!edit.TryGetCurrentPattern(TextPattern.Pattern, out pattern)) return false;
            var range = ((TextPattern)pattern).DocumentRange;
            if (range == null) return false;
            if (range.CompareEndpoints(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End) == 0) return true;
            var first = range.Clone();
            first.MoveEndpointByRange(TextPatternRangeEndpoint.End, range, TextPatternRangeEndpoint.Start);
            first.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, 2);
            return first.CompareEndpoints(TextPatternRangeEndpoint.End, range, TextPatternRangeEndpoint.End) == 0 &&
                string.IsNullOrWhiteSpace(first.GetText(2));
        }

        private static bool Same(AutomationElement a, AutomationElement b)
        {
            return a != null && b != null && Automation.Compare(a, b);
        }

        private static bool TitleInHeader(AutomationElement edit, string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return false;
            var walker = TreeWalker.ControlViewWalker;
            AutomationElement pane = edit;
            for (int i = 0; i < 7 && pane != null; i++, pane = walker.GetParent(pane))
            {
                if ((pane.Current.ClassName ?? "").IndexOf("thread-pane", StringComparison.Ordinal) < 0) continue;
                var paneBounds = pane.Current.BoundingRectangle;
                for (int j = 0; j < 4 && pane != null; j++, pane = walker.GetParent(pane))
                {
                    var rect = pane.Current.BoundingRectangle;
                    var matches = pane.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.NameProperty, title));
                    int count = 0;
                    foreach (AutomationElement match in matches)
                        if (!match.Current.IsOffscreen && match.Current.BoundingRectangle.Top < rect.Top + 120 &&
                            match.Current.BoundingRectangle.Left >= paneBounds.Left - 40 &&
                            (match.Current.ControlType == ControlType.Text || match.Current.ControlType == ControlType.Button)) count++;
                    if (count > 0) return count == 1;
                }
                return false;
            }
            return false;
        }

        private static DraftState Composer(DraftTarget target, bool storedDraft, out AutomationElement button)
        {
            button = null;
            if (!HasSingleAppWindow(target.Window) || !InputUnchanged(target)) return DraftState.Unknown;
            try
            {
                var win = AutomationElement.FromHandle(target.Window);
                var edits = win.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
                AutomationElement edit = null;
                foreach (AutomationElement e in edits)
                    if (!e.Current.IsOffscreen && e.Current.IsEnabled && string.Equals(e.Current.ClassName, "ProseMirror", StringComparison.Ordinal))
                    { if (edit != null) return DraftState.Unknown; edit = e; }
                if (edit == null || !TitleInHeader(edit, target.Title)) return DraftState.Unknown;

                var walker = TreeWalker.ControlViewWalker;
                var group = walker.GetParent(edit);
                if (group == null || group.Current.ControlType != ControlType.Group) return DraftState.Unknown;
                var buttons = group.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
                foreach (AutomationElement e in buttons)
                    if (IsSend(e)) { if (button != null) return DraftState.Unknown; button = e; }
                if (button == null || !Same(walker.GetParent(button), group)) return DraftState.Unknown;
                object invoke;
                if (!button.TryGetCurrentPattern(InvokePattern.Pattern, out invoke)) return DraftState.Unknown;
                if (button.Current.IsEnabled) return DraftState.Occupied; // text OR attachment; no draft content extraction
                if (storedDraft || !ConfirmBlank(edit)) return DraftState.Unknown;

                // A disabled Send control could mean a pending upload or another disabled state.
                // Check the *same* composer group for attachment/removal/progress controls as well.
                foreach (AutomationElement child in group.FindAll(TreeScope.Descendants, Condition.TrueCondition))
                {
                    if (child.Current.IsOffscreen) continue;
                    if (child.Current.ControlType == ControlType.ProgressBar || child.Current.ControlType == ControlType.Image)
                        return DraftState.Unknown;
                    if (child.Current.ControlType != ControlType.Button) continue;
                    string name = child.Current.Name ?? "";
                    if (
                        (name.StartsWith("Remove ", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Удалить ", StringComparison.OrdinalIgnoreCase) ||
                         name.StartsWith("Видалити ", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Eliminar ", StringComparison.OrdinalIgnoreCase) ||
                         name.StartsWith("Remover ", StringComparison.OrdinalIgnoreCase))) return DraftState.Unknown;
                }
                return DraftState.Empty;
            }
            catch { button = null; return DraftState.Unknown; }
        }

        private static string Scope(string owner) { return "electron-owner-atoms:" + owner; }

        private static bool ReadState(DraftTarget target, out bool routeMatches, out bool storedDraft, bool initialize)
        {
            routeMatches = false; storedDraft = true;
            try
            {
                using (var db = new ReadDatabase(target.Database))
                {
                    string owner = Serializer().DeserializeObject(db.Query("SELECT value FROM settings WHERE scope='global' AND key='electron-renderer-content-owner' LIMIT 2") ?? "null") as string;
                    if (owner == null || owner.Length != 64) return false;
                    foreach (char ch in owner) if (!Uri.IsHexDigit(ch)) return false;
                    string scope = Scope(owner);
                    string mapping = db.Query("SELECT value FROM settings WHERE scope=?1 AND key=?2 LIMIT 2", scope, "thread-client-id-v1:local%3A" + target.ThreadId);
                    string alias = Serializer().DeserializeObject(mapping ?? "null") as string;
                    if (mapping != null && !IsThreadAlias(alias, target.ThreadId)) return false;
                    if (mapping != null && db.Query("SELECT count(*) FROM settings WHERE scope=?1 AND key LIKE 'thread-client-id-v1:local%' AND value=?2", scope, mapping) != "1") return false;
                    if (!initialize && (!string.Equals(owner, target.Owner, StringComparison.Ordinal) || !string.Equals(alias, target.Alias, StringComparison.Ordinal))) return false;
                    target.Owner = owner; target.Alias = alias;
                    string route = db.Query("SELECT value FROM settings WHERE scope=?1 AND key='desktop-last-route-v1' LIMIT 2", scope);
                    if (Route(route) == null) return false;
                    routeMatches = RouteMatches(route, target.ThreadId, alias);
                    // Project metadata only: do not retrieve prompt documents, attachment names or content.
                    const string keys = " AND key IN ('composer-prompt-drafts-v1','composer-prompt-drafts-v2','composer-retained-documents-v1')";
                    string malformed = db.Query("SELECT count(*) FROM settings WHERE (scope='atom' OR scope=?1)" + keys + " AND CASE WHEN json_valid(value) THEN json_type(value)<>'object' ELSE 1 END", scope);
                    if (malformed != "0") return false;
                    string count = db.Query("SELECT count(*) FROM settings,json_each(settings.value) d WHERE (settings.scope='atom' OR settings.scope=?1) AND settings.key IN ('composer-prompt-drafts-v1','composer-prompt-drafts-v2','composer-retained-documents-v1') AND (instr(lower(CAST(d.key AS TEXT)),lower(?2))>0 OR (?3<>'' AND instr(lower(CAST(d.key AS TEXT)),lower(?3))>0) OR settings.key='composer-retained-documents-v1')", scope, target.ThreadId, alias ?? "");
                    storedDraft = count != "0";
                    return db.Query("SELECT value FROM settings WHERE scope='global' AND key='electron-renderer-content-owner' LIMIT 2") == Serializer().Serialize(owner);
                }
            }
            catch { return false; }
        }

        internal static DraftTarget Probe(ThreadInfo ti, Action<string> log, bool manual = false)
        {
            var target = new DraftTarget { State = DraftState.Unknown };
            Guid id;
            if (ti == null || !Guid.TryParseExact(ti.Id, "D", out id) || string.IsNullOrEmpty(ti.FilePath)) return target;
            string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
            try
            {
                if (!Path.GetFullPath(ti.FilePath).StartsWith(Path.GetFullPath(home).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return target;
                target.Database = Path.Combine(home, ".codex-global-state.sqlite");
                target.ThreadId = id.ToString("D"); target.Title = ti.Title;
                string suffix = " \u00b7 " + target.ThreadId.Substring(0, 8);
                if (!string.IsNullOrEmpty(target.Title) && target.Title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    target.Title = target.Title.Substring(0, target.Title.Length - suffix.Length);
                uint stamp;
                if (!TryInputStamp(out stamp)) return target;
                target.InputStamp = stamp;
                // An explicit Continue click can proceed sooner than unattended automation,
                // but any subsequent user input must still cancel the probe.
                int idleMs = manual ? 500 : 2500;
                for (int i = 0; i < 10 && !IdleSince(stamp, idleMs); i++) { Thread.Sleep(250); if (!InputUnchanged(target)) return target; }
                if (!InputUnchanged(target) || !IdleSince(stamp, idleMs)) return target;
                bool routeMatches, storedDraft;
                if (!ReadState(target, out routeMatches, out storedDraft, true)) return target;
                target.PreviousWindow = Interop.GetForegroundWindow();
                bool ambiguous;
                target.Window = UniqueWindow(out ambiguous);
                if (ambiguous) return target;
                target.WasMinimized = target.Window != IntPtr.Zero && Interop.IsIconic(target.Window);
                if (target.Window != IntPtr.Zero)
                {
                    // Capture normal bounds and the restore-to-maximized flag BEFORE navigation or maximizing.
                    if (!TryPlacement(target.Window, out target.OriginalPlacement) ||
                        GetWindowThreadProcessId(target.Window, out target.OriginalProcessId) == 0) return target;
                    target.HasOriginalPlacement = true;
                }
                bool previousRouteMatches = routeMatches;
                if (!routeMatches || !HasSingleAppWindow(target.Window))
                {
                    if (!InputUnchanged(target)) return target;
                    target.WindowTouched = true;
                    if (!CodexMonitor.OpenThreadDeepLink(target.ThreadId)) return target;
                    int stable = 0;
                    for (int i = 0; i < 60 && InputUnchanged(target); i++)
                    {
                        Thread.Sleep(250);
                        if (!ReadState(target, out routeMatches, out storedDraft, false)) { stable = 0; continue; }
                        IntPtr current = UniqueWindow();
                        if (target.Window != IntPtr.Zero && current != target.Window) return target;
                        if (current != IntPtr.Zero) target.Window = current;
                        if (!routeMatches || target.Window == IntPtr.Zero || current != target.Window) { stable = 0; continue; }
                        if (++stable >= 4) break;
                    }
                    if (stable < 4) return target;
                    target.RouteChanged = !previousRouteMatches;
                }
                else Thread.Sleep(350); // allow a persisted draft's debounced metadata to settle
                if (!InputUnchanged(target) || !ReadState(target, out routeMatches, out storedDraft, false) || !routeMatches) return target;
                // Maximize the exact positively identified Codex window for a consistent composer layout.
                // Do not maximize an unrelated foreground window or race with active user interaction.
                if (target.Window == IntPtr.Zero || UniqueWindow() != target.Window || !InputUnchanged(target)) return target;
                WindowPlacement beforeMaximize;
                if (!TryPlacement(target.Window, out beforeMaximize)) return target;
                if (beforeMaximize.ShowCommand != 3 || !HasSingleAppWindow(target.Window))
                {
                    target.WindowTouched = true;
                    ShowWindow(target.Window, 3); // SW_MAXIMIZE (including a previously minimized Codex window)
                    if (InputUnchanged(target) && Interop.GetForegroundWindow() != target.Window) SetForegroundWindow(target.Window);
                }
                int layoutStable = 0;
                for (int i = 0; i < 16 && InputUnchanged(target); i++)
                {
                    Thread.Sleep(250);
                    WindowPlacement currentPlacement;
                    if (!HasSingleAppWindow(target.Window) || !TryPlacement(target.Window, out currentPlacement) ||
                        currentPlacement.ShowCommand != 3 || !ReadState(target, out routeMatches, out storedDraft, false) || !routeMatches)
                    { layoutStable = 0; continue; }
                    if (++layoutStable >= 3) break;
                }
                if (layoutStable < 3 || !InputUnchanged(target)) return target;
                AutomationElement button;
                target.State = Composer(target, storedDraft, out button);
                return target;
            }
            catch { return target; }
        }

        internal static bool Verify(DraftTarget target, DraftState expectedState)
        {
            if (target == null || expectedState == DraftState.Unknown || target.State != expectedState || !InputUnchanged(target)) return false;
            bool route, stored;
            AutomationElement button;
            return ReadState(target, out route, out stored, false) && route && Composer(target, stored, out button) == expectedState && InputUnchanged(target);
        }

        internal static QueueSubmission TryInvoke(DraftTarget target, Func<Action, bool> authorize, Action<string> log)
        {
            if (target == null || authorize == null || target.State != DraftState.Occupied) return QueueSubmission.NotSubmitted;
            bool attempted = false, returned = false;
            try
            {
                authorize(delegate
                {
                    bool route, stored;
                    AutomationElement button;
                    if (!InputUnchanged(target) || !ReadState(target, out route, out stored, false) || !route ||
                        Composer(target, stored, out button) != DraftState.Occupied) return;
                    object pattern;
                    if (!button.TryGetCurrentPattern(InvokePattern.Pattern, out pattern) || !button.Current.IsEnabled ||
                        !ReadState(target, out route, out stored, false) || !route || !InputUnchanged(target) || !HasSingleAppWindow(target.Window)) return;
                    attempted = true;
                    ((InvokePattern)pattern).Invoke();
                    returned = true;
                });
            }
            catch { }
            return returned ? QueueSubmission.Accepted : (attempted ? QueueSubmission.Uncertain : QueueSubmission.NotSubmitted);
        }

        internal static bool HasNewDraftReceipt(ThreadInfo ti, long fromOffset)
        {
            if (ti == null || string.IsNullOrEmpty(ti.FilePath) || fromOffset < 0) return false;
            try
            {
                using (var fs = new FileStream(ti.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fromOffset > fs.Length || fs.Length - fromOffset > 16L * 1024L * 1024L) return false;
                    fs.Position = fromOffset;
                    if (fromOffset > 0)
                    {
                        fs.Position--;
                        if (fs.ReadByte() != 10)
                        {
                            int b;
                            do { b = fs.ReadByte(); } while (b != 10 && b >= 0);
                        }
                    }
                    var serializer = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                    using (var reader = new StreamReader(fs, new UTF8Encoding(false, true)))
                    {
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            if (line.Length > serializer.MaxJsonLength || line.IndexOf("user_message", StringComparison.Ordinal) < 0) continue;
                            Dictionary<string, object> record;
                            try { record = serializer.DeserializeObject(line) as Dictionary<string, object>; } catch { continue; }
                            object type, payloadValue, payloadType;
                            if (record == null || !record.TryGetValue("type", out type) || !Equals(type, "event_msg") ||
                                !record.TryGetValue("payload", out payloadValue)) continue;
                            var payload = payloadValue as Dictionary<string, object>;
                            // A new native user-message event is evidence even for an attachment-only prompt.
                            // Do not inspect, compare, save or copy the existing composer body.
                            if (payload != null && payload.TryGetValue("type", out payloadType) && Equals(payloadType, "user_message")) return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        internal static void RestoreWindow(DraftTarget target)
        {
            try
            {
                if (target == null || !target.WindowTouched || !InputUnchanged(target) || target.Window == IntPtr.Zero ||
                    UniqueWindow() != target.Window || Interop.GetForegroundWindow() != target.Window) return;
                uint pid;
                if (target.HasOriginalPlacement && GetWindowThreadProcessId(target.Window, out pid) != 0 && pid == target.OriginalProcessId)
                {
                    WindowPlacement original = target.OriginalPlacement;
                    if (InputUnchanged(target) && !SetWindowPlacement(target.Window, ref original) && target.WasMinimized && InputUnchanged(target))
                        ShowWindow(target.Window, 6); // best effort if Windows refuses the saved placement
                }
                // A newly launched Codex stays running. Never kill its process or close any chat.
                // Restore prior application focus only if the user has not interacted since automation began.
                if (InputUnchanged(target) && target.PreviousWindow != IntPtr.Zero && target.PreviousWindow != target.Window && IsWindow(target.PreviousWindow))
                    SetForegroundWindow(target.PreviousWindow);
            }
            catch { }
        }

        // SQLite metadata reader (system SQLite, read-only, narrow parameterized projections).
        private sealed class ReadDatabase : IDisposable
        {
            private IntPtr _db;
            private const string Dll = "winsqlite3.dll";
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Dll)] private static extern int sqlite3_open_v2(byte[] path, out IntPtr db, int flags, IntPtr vfs);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Dll)] private static extern int sqlite3_close(IntPtr db);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Dll)] private static extern int sqlite3_busy_timeout(IntPtr db, int ms);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Dll)] private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int length, out IntPtr stmt, IntPtr tail);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Dll)] private static extern int sqlite3_bind_text(IntPtr stmt, int index, byte[] text, int length, IntPtr free);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Dll)] private static extern int sqlite3_step(IntPtr stmt);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Dll)] private static extern IntPtr sqlite3_column_text(IntPtr stmt, int index);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Dll)] private static extern int sqlite3_column_bytes(IntPtr stmt, int index);
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Dll)] private static extern int sqlite3_finalize(IntPtr stmt);
            private static byte[] Z(string s) { return Encoding.UTF8.GetBytes(s + "\0"); }
            internal ReadDatabase(string path)
            {
                if (!File.Exists(path) || sqlite3_open_v2(Z(path), out _db, 1, IntPtr.Zero) != 0)
                { Dispose(); throw new IOException(); }
                sqlite3_busy_timeout(_db, 150);
            }
            internal string Query(string sql, params string[] parameters)
            {
                IntPtr stmt = IntPtr.Zero;
                try
                {
                    if (sqlite3_prepare_v2(_db, Z(sql), -1, out stmt, IntPtr.Zero) != 0) throw new IOException();
                    for (int i = 0; i < parameters.Length; i++)
                        if (sqlite3_bind_text(stmt, i + 1, Z(parameters[i]), -1, new IntPtr(-1)) != 0) throw new IOException();
                    int rc = sqlite3_step(stmt);
                    if (rc == 101) return null;
                    if (rc != 100) throw new IOException();
                    IntPtr p = sqlite3_column_text(stmt, 0);
                    int n = sqlite3_column_bytes(stmt, 0);
                    if (p == IntPtr.Zero || n < 0 || n > 256 * 1024) throw new IOException();
                    byte[] data = new byte[n]; Marshal.Copy(p, data, 0, n);
                    string result = new UTF8Encoding(false, true).GetString(data);
                    if (sqlite3_step(stmt) != 101) throw new IOException();
                    return result;
                }
                finally { if (stmt != IntPtr.Zero) sqlite3_finalize(stmt); }
            }
            public void Dispose() { if (_db != IntPtr.Zero) { sqlite3_close(_db); _db = IntPtr.Zero; } }
        }
    }
}
