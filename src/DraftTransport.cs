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
        internal bool HasInputStamp;
        internal string Title;
        internal string FailureReason;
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
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr window);
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint from, uint to, bool attach);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

        private static bool AcquireForeground(DraftTarget target)
        {
            bool route, stored;
            if (!ReadState(target, out route, out stored, false) || !route || UniqueWindow() != target.Window) return false;
            if (Interop.GetForegroundWindow() == target.Window) return true;
            SetForegroundWindow(target.Window);
            if (Interop.GetForegroundWindow() == target.Window) return true;
            IntPtr previous = Interop.GetForegroundWindow();
            uint unused;
            uint previousThread = previous == IntPtr.Zero ? 0 : GetWindowThreadProcessId(previous, out unused);
            uint currentThread = GetCurrentThreadId();
            bool attached = false;
            try
            {
                if (!ReadState(target, out route, out stored, false) || !route || UniqueWindow() != target.Window) return false;
                if (previousThread != 0 && previousThread != currentThread) attached = AttachThreadInput(previousThread, currentThread, true);
                if (UniqueWindow() != target.Window) return false;
                BringWindowToTop(target.Window);
                SetForegroundWindow(target.Window);
            }
            finally { if (attached) AttachThreadInput(previousThread, currentThread, false); }
            return Interop.GetForegroundWindow() == target.Window;
        }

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
            return target.HasInputStamp && TryInputStamp(out stamp) && stamp == target.InputStamp;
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

        internal static bool HasClassToken(string className, string token)
        {
            if (string.IsNullOrEmpty(className) || string.IsNullOrEmpty(token)) return false;
            foreach (string part in className.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
                if (string.Equals(part, token, StringComparison.Ordinal)) return true;
            return false;
        }

        private static bool IsSend(AutomationElement element)
        {
            if (element.Current.ControlType != ControlType.Button || element.Current.IsOffscreen ||
                !HasClassToken(element.Current.ClassName, "size-token-button-composer")) return false;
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
                if (!IsThreadPaneClass(pane.Current.ClassName)) continue;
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

        // The current Codex renderer exposes aria-current=page on its selected sidebar row,
        // but the legacy .NET UIA wrapper omits AriaProperties. Use the documented native UIA
        // interface to read precisely that property, not CSS selectors or a generic title match.
        [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface NativeAutomation
        {
            void Slot01(); void Slot02(); void Slot03();
            NativeElement ElementFromHandle(IntPtr window);
            void Slot05(); void Slot06(); void Slot07(); void Slot08(); void Slot09(); void Slot10();
            void Slot11(); void Slot12(); void Slot13(); void Slot14(); void Slot15(); void Slot16();
            void Slot17(); void Slot18(); void Slot19(); void Slot20();
            NativeCondition CreatePropertyCondition(int property, [MarshalAs(UnmanagedType.Struct)] object value);
        }
        [ComImport, Guid("352ffba8-0973-437c-a61f-f64cafd81df9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface NativeCondition { }
        [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface NativeElement
        {
            void Slot01(); void Slot02(); void Slot03();
            NativeElementArray FindAll(int scope, NativeCondition condition);
            void Slot05(); void Slot06(); void Slot07();
            [return: MarshalAs(UnmanagedType.Struct)] object GetCurrentPropertyValue(int property);
        }
        [ComImport, Guid("14314595-b4bc-4055-95f2-58f2e42c9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface NativeElementArray
        {
            int Length { get; }
            NativeElement GetElement(int index);
        }

        internal static bool IsCurrentPage(string ariaProperties)
        {
            if (string.IsNullOrEmpty(ariaProperties)) return false;
            foreach (string field in ariaProperties.Split(';'))
                if (string.Equals(field.Trim(), "current=page", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static void ReleaseCom(object instance)
        {
            if (instance != null && Marshal.IsComObject(instance)) try { Marshal.ReleaseComObject(instance); } catch { }
        }

        private static bool ActiveSidebarTitle(IntPtr window, string title)
        {
            if (window == IntPtr.Zero || string.IsNullOrWhiteSpace(title)) return false;
            NativeAutomation automation = null;
            NativeElement root = null;
            NativeCondition match = null;
            NativeElementArray elements = null;
            try
            {
                automation = (NativeAutomation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("ff48dba4-60ef-4201-aa87-54103eef594e")));
                root = automation.ElementFromHandle(window);
                match = automation.CreatePropertyCondition(30005, title); // UIA_NamePropertyId
                elements = root.FindAll(4, match); // TreeScope_Descendants
                if (elements.Length > 50) return false;
                int active = 0;
                for (int i = 0; i < elements.Length; i++)
                {
                    NativeElement e = null;
                    try
                    {
                        e = elements.GetElement(i);
                        if (!Equals(e.GetCurrentPropertyValue(30003), 50000) || // UIA_ButtonControlTypeId
                            !Equals(e.GetCurrentPropertyValue(30022), false) || // UIA_IsOffscreenPropertyId
                            !HasClassToken(e.GetCurrentPropertyValue(30012) as string, "sidebar-item")) continue;
                        if (IsCurrentPage(e.GetCurrentPropertyValue(30102) as string)) active++; // UIA_AriaPropertiesPropertyId
                    }
                    finally { ReleaseCom(e); }
                }
                return active == 1;
            }
            catch { return false; }
            finally { ReleaseCom(elements); ReleaseCom(match); ReleaseCom(root); ReleaseCom(automation); }
        }

        internal static bool IsThreadPaneClass(string className)
        {
            // Docked Dot conversation and Codex Work's transcript use different verified containers.
            return HasClassToken(className, "thread-pane") || HasClassToken(className, "thread-scroll-container");
        }

        private static bool InThreadPane(AutomationElement edit)
        {
            var walker = TreeWalker.ControlViewWalker;
            for (int i = 0; i < 7 && edit != null; i++, edit = walker.GetParent(edit))
                if (IsThreadPaneClass(edit.Current.ClassName)) return true;
            return false;
        }

        private static DraftState Composer(DraftTarget target, bool storedDraft, out AutomationElement button)
        {
            button = null;
            target.FailureReason = Loc.T("Окно Codex не подтверждено", "Codex window is not verified", "Вікно Codex не підтверджено");
            if (!HasSingleAppWindow(target.Window)) return DraftState.Unknown;
            try
            {
                target.FailureReason = Loc.T("Редактор сообщения не найден однозначно", "Message composer is not unique", "Редактор повідомлення не знайдено однозначно");
                var win = AutomationElement.FromHandle(target.Window);
                var edits = win.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
                AutomationElement edit = null;
                foreach (AutomationElement e in edits)
                    if (!e.Current.IsOffscreen && e.Current.IsEnabled && HasClassToken(e.Current.ClassName, "ProseMirror"))
                    { if (edit != null) return DraftState.Unknown; edit = e; }
                if (edit == null || !InThreadPane(edit)) return DraftState.Unknown;
                target.FailureReason = Loc.T("Активный чат не подтверждён интерфейсом", "Active chat is not verified by the interface", "Активний чат не підтверджено інтерфейсом");
                if (!TitleInHeader(edit, target.Title) && !ActiveSidebarTitle(target.Window, target.Title)) return DraftState.Unknown;
                target.FailureReason = Loc.T("Кнопка отправки не найдена однозначно", "Send button is not unique", "Кнопку надсилання не знайдено однозначно");

                var walker = TreeWalker.ControlViewWalker;
                var group = walker.GetParent(edit);
                if (group == null || group.Current.ControlType != ControlType.Group) return DraftState.Unknown;
                var buttons = group.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
                foreach (AutomationElement e in buttons)
                    if (IsSend(e)) { if (button != null) return DraftState.Unknown; button = e; }
                if (button == null || !Same(walker.GetParent(button), group)) return DraftState.Unknown;
                object invoke;
                if (!button.TryGetCurrentPattern(InvokePattern.Pattern, out invoke)) return DraftState.Unknown;
                if (button.Current.IsEnabled) { target.FailureReason = null; return DraftState.Occupied; } // text OR attachment; no draft content extraction
                target.FailureReason = Loc.T("Черновик есть, но кнопка отправки пока недоступна", "Draft exists but Send is currently disabled", "Чернетка є, але кнопка надсилання поки недоступна");
                if (storedDraft) return DraftState.Unknown;
                target.FailureReason = Loc.T("Пустой редактор не подтверждён", "Empty composer is not verified", "Порожній редактор не підтверджено");
                if (!ConfirmBlank(edit)) return DraftState.Unknown;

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
                target.FailureReason = null;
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
            var target = new DraftTarget { State = DraftState.Unknown, FailureReason = Loc.T("Неверный или неподдерживаемый чат", "Invalid or unsupported chat", "Неправильний або непідтримуваний чат") };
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
                // Input timestamps are solely for best-effort restoration of the previous window.
                // Ordinary mouse/keyboard activity is not a dispatch condition. Exact selected
                // route, current page and composer identity are checked again at submission.
                target.HasInputStamp = TryInputStamp(out target.InputStamp);
                bool routeMatches, storedDraft;
                target.FailureReason = Loc.T("Не удалось прочитать состояние рабочего чата", "Could not read the desktop chat state", "Не вдалося прочитати стан робочого чату");
                if (!ReadState(target, out routeMatches, out storedDraft, true)) return target;
                target.PreviousWindow = Interop.GetForegroundWindow();
                target.FailureReason = Loc.T("Окно Codex не найдено однозначно", "Codex window is not unique", "Вікно Codex не знайдено однозначно");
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
                    target.FailureReason = Loc.T("Выбранный чат не открылся", "Selected chat did not open", "Вибраний чат не відкрився");
                    target.WindowTouched = true;
                    bool coldStart = target.Window == IntPtr.Zero;
                    if (!CodexMonitor.OpenThreadDeepLink(target.ThreadId)) return target;
                    int stable = 0;
                    for (int i = 0; i < (coldStart ? 100 : 60); i++) // allow up to 25s for a cold app launch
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
                target.FailureReason = Loc.T("Маршрут выбранного чата не подтверждён", "Selected chat route is not verified", "Маршрут вибраного чату не підтверджено");
                if (!ReadState(target, out routeMatches, out storedDraft, false) || !routeMatches) return target;
                // Maximize the exact positively identified Codex window for a consistent composer layout.
                // Do not maximize an unrelated foreground window.
                if (target.Window == IntPtr.Zero || UniqueWindow() != target.Window) return target;
                WindowPlacement beforeMaximize;
                if (!TryPlacement(target.Window, out beforeMaximize)) return target;
                target.FailureReason = Loc.T("Не удалось активировать и развернуть Codex", "Could not activate and maximize Codex", "Не вдалося активувати й розгорнути Codex");
                if (beforeMaximize.ShowCommand != 3 || !HasSingleAppWindow(target.Window))
                {
                    target.WindowTouched = true;
                    ShowWindow(target.Window, 3); // SW_MAXIMIZE (including a previously minimized Codex window)
                    if (Interop.GetForegroundWindow() != target.Window) AcquireForeground(target);
                }
                int layoutStable = 0;
                for (int i = 0; i < 16; i++)
                {
                    Thread.Sleep(250);
                    WindowPlacement currentPlacement;
                    if (Interop.GetForegroundWindow() != target.Window && i == 3 &&
                        ReadState(target, out routeMatches, out storedDraft, false) && routeMatches) AcquireForeground(target);
                    if (!HasSingleAppWindow(target.Window) || !TryPlacement(target.Window, out currentPlacement) ||
                        currentPlacement.ShowCommand != 3 || !ReadState(target, out routeMatches, out storedDraft, false) || !routeMatches)
                    { layoutStable = 0; continue; }
                    if (++layoutStable >= 3) break;
                }
                if (layoutStable < 3) return target;
                AutomationElement button;
                target.State = Composer(target, storedDraft, out button);
                if (target.State != DraftState.Unknown && (!ReadState(target, out routeMatches, out storedDraft, false) || !routeMatches || !HasSingleAppWindow(target.Window)))
                {
                    target.State = DraftState.Unknown;
                    target.FailureReason = Loc.T("Выбранный чат изменился", "Selected chat changed", "Вибраний чат змінився");
                }
                return target;
            }
            catch { return target; }
        }

        internal static bool Verify(DraftTarget target, DraftState expectedState)
        {
            if (target == null || expectedState == DraftState.Unknown || target.State != expectedState) return false;
            bool route, stored;
            AutomationElement button;
            return ReadState(target, out route, out stored, false) && route && Composer(target, stored, out button) == expectedState &&
                ReadState(target, out route, out stored, false) && route &&
                (expectedState != DraftState.Empty || !stored) && HasSingleAppWindow(target.Window);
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
                    if (!ReadState(target, out route, out stored, false) || !route ||
                        Composer(target, stored, out button) != DraftState.Occupied) return;
                    object pattern;
                    if (!button.TryGetCurrentPattern(InvokePattern.Pattern, out pattern) || !button.Current.IsEnabled ||
                        !ReadState(target, out route, out stored, false) || !route || !HasSingleAppWindow(target.Window)) return;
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
                            if (line.Length > serializer.MaxJsonLength || (line.IndexOf("user_message", StringComparison.Ordinal) < 0 &&
                                (line.IndexOf("response_item",StringComparison.Ordinal) < 0 || line.IndexOf("\"user\"",StringComparison.Ordinal) < 0))) continue;
                            Dictionary<string, object> record;
                            try { record = serializer.DeserializeObject(line) as Dictionary<string, object>; } catch { continue; }
                            object type, payloadValue, payloadType;
                            if (record == null || !record.TryGetValue("type", out type) ||
                                !record.TryGetValue("payload", out payloadValue)) continue;
                            var payload = payloadValue as Dictionary<string, object>;
                            // A new native user-message event is evidence even for an attachment-only prompt.
                            // Do not inspect, compare, save or copy the existing composer body.
                            if (payload == null || !payload.TryGetValue("type",out payloadType)) continue;
                            if (Equals(type,"event_msg") && Equals(payloadType,"user_message")) return true;
                            object role;
                            // New Codex Work logs persist the user message as a response_item,
                            // rather than event_msg/user_message. Do not copy its contents.
                            if (Equals(type,"response_item") && Equals(payloadType,"message") &&
                                payload.TryGetValue("role",out role) && Equals(role,"user")) return true;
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
                else if (!target.HasOriginalPlacement && InputUnchanged(target))
                {
                    // We opened this window solely for continuation. Minimize it instead of
                    // terminating Codex and risking interruption of the newly started turn.
                    ShowWindow(target.Window, 6);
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
