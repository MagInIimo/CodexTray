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
    internal enum ComposerAction { Unknown, Send, VoicePlaceholder, Busy }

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
        internal string DiagnosticReason;
        internal bool WaitingForComposer;
        internal bool RequiresRouteTransition;
        internal bool RouteTransitionProven;
        internal string DatabaseIdentity;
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
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] private static extern int GetPackageFamilyName(IntPtr process,ref uint length,StringBuilder family);
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeFileIdentity
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Creation,Access,Write;
            public uint VolumeSerial,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
        }
        [DllImport("kernel32.dll",SetLastError=true)] private static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file,out NativeFileIdentity info);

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

        // A voice action is a *placeholder* for an empty composer, not a Send
        // action. Match only exact known labels and never invoke its control.
        private static readonly string[] VoiceNames = { "Начать голосовой чат", "Start voice chat", "Start a voice chat",
            "Почати голосовий чат", "Розпочати голосовий чат", "Почати голосову розмову", "Розпочати голосову розмову",
            "Iniciar chat de voz", "Iniciar conversa por voz", "Sprachchat starten", "Démarrer un chat vocal" };
        private static readonly string[] EmptyLabels = { "Работайте с Codex", "Work with Codex",
            "Працюйте разом із Codex", "Працюйте разом з Codex", "Працюйте з Codex",
            "Trabaja con Codex", "Trabalhe com o Codex", "Mit Codex arbeiten", "Travailler avec Codex" };

        private static readonly string[] BusyNames = { "Stop", "Stop generating", "Stop response", "Остановить", "Остановить генерацию", "Зупинити", "Зупинити генерацію", "Detener", "Detener generación", "Parar", "Parar geração", "Stopp", "Generierung stoppen", "Arrêter", "Arrêter la génération" };

        internal static ComposerAction PrimaryAction(string name)
        {
            foreach (string allowed in BusyNames)
                if (string.Equals(name, allowed, StringComparison.OrdinalIgnoreCase)) return ComposerAction.Busy;
            foreach (string allowed in SendNames)
                if (string.Equals(name, allowed, StringComparison.OrdinalIgnoreCase)) return ComposerAction.Send;
            foreach (string allowed in VoiceNames)
                if (string.Equals(name, allowed, StringComparison.OrdinalIgnoreCase)) return ComposerAction.VoicePlaceholder;
            return ComposerAction.Unknown;
        }

        internal static bool IsKnownEmptyLabel(string text)
        {
            if (text == null) return false;
            foreach (string label in EmptyLabels)
                if (string.Equals(text, label, StringComparison.Ordinal)) return true;
            return false;
        }

        // Pure fail-closed classification shared by production and deterministic tests.
        // An enabled, actually identified Send can submit the existing draft only
        // when there is no visible pending progress. A voice CTA cannot submit.
        internal static DraftState ClassifyComposer(ComposerAction action, int primaryCount, bool directParent,
            bool enabled, bool invokable, bool storedDraft, bool boundedTextBlank,
            bool verifiedValueBlank, bool structuralBlank, bool unknownAttachment, bool progress, out bool waiting)
        {
            waiting = false;
            if (primaryCount != 1 || !directParent) return DraftState.Unknown;
            if (action == ComposerAction.Busy) { waiting = true; return DraftState.Unknown; }
            // Unknown localized primary controls are NEVER invoked. A positively verified
            // empty editor can still use the existing exact-thread queue transport.
            if (action == ComposerAction.Unknown)
            {
                if (enabled && !storedDraft && !unknownAttachment && !progress && verifiedValueBlank && structuralBlank)
                    return DraftState.Empty;
                waiting = progress || storedDraft || unknownAttachment;
                return DraftState.Unknown;
            }
            if (action == ComposerAction.Send && !invokable) return DraftState.Unknown;
            if (progress || (action == ComposerAction.VoicePlaceholder && !enabled)) { waiting = true; return DraftState.Unknown; }
            if (action == ComposerAction.Send && enabled) return DraftState.Occupied;
            if (storedDraft || unknownAttachment) { waiting = true; return DraftState.Unknown; }
            // ValuePattern may correctly report an empty edit while Chromium's
            // TextPattern DocumentRange includes unrelated placeholder content.
            // Only a positively verified empty value AND an exact trailingBreak
            // structural marker permit the voice/placeholder path.
            bool empty = verifiedValueBlank && structuralBlank;
            if (action == ComposerAction.Send) empty = empty || boundedTextBlank;
            if (empty) return DraftState.Empty;
            waiting = true;
            return DraftState.Unknown;
        }

        private static bool IsPrimary(AutomationElement element)
        {
            return element.Current.ControlType == ControlType.Button && !element.Current.IsOffscreen &&
                HasClassToken(element.Current.ClassName, "size-token-button-composer");
        }

        private static bool IsSend(AutomationElement element)
        {
            return IsPrimary(element) && PrimaryAction(element.Current.Name) == ComposerAction.Send;
        }

        private static IntPtr UniqueWindow()
        {
            bool ambiguous;
            return UniqueWindow(out ambiguous);
        }

        internal static bool IsPackagedCodexPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string file=Path.GetFileName(path);
            return (string.Equals(file,"ChatGPT.exe",StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(file,"Codex.exe",StringComparison.OrdinalIgnoreCase)) &&
                path.IndexOf("\\WindowsApps\\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0;
        }

        internal static bool IsCodexPackageFamily(string family)
        {
            return string.Equals(family,"OpenAI.Codex_2p2nqsd0c76g0",StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRealCodexPackage(Process process)
        {
            uint length=256;
            var family=new StringBuilder((int)length);
            return GetPackageFamilyName(process.Handle,ref length,family)==0 && IsCodexPackageFamily(family.ToString());
        }

        private static IntPtr UniqueWindow(out bool ambiguous)
        {
            bool uncertain=false;
            IntPtr result=IntPtr.Zero;
            try
            {
                Interop.EnumWindows(delegate(IntPtr hwnd,IntPtr ignored)
                {
                    if (!Interop.IsWindowVisible(hwnd)) return true;
                    var cls=new StringBuilder(128);
                    Interop.GetClassName(hwnd,cls,cls.Capacity);
                    if (!string.Equals(cls.ToString(),"Chrome_WidgetWin_1",StringComparison.Ordinal)) return true;
                    uint pid;
                    if (GetWindowThreadProcessId(hwnd,out pid)==0) return true;
                    bool candidate=false;
                    try
                    {
                        using (Process p=Process.GetProcessById((int)pid))
                        {
                            candidate=string.Equals(p.ProcessName,"ChatGPT",StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(p.ProcessName,"Codex",StringComparison.OrdinalIgnoreCase);
                            if (!candidate || !IsPackagedCodexPath(p.MainModule.FileName) || !IsRealCodexPackage(p)) return true;
                        }
                        if (result!=IntPtr.Zero && result!=hwnd) { uncertain=true; return false; }
                        result=hwnd;
                    }
                    catch { if (candidate) uncertain=true; }
                    return true;
                },IntPtr.Zero);
            }
            catch { uncertain=true; }
            ambiguous=uncertain;
            return ambiguous?IntPtr.Zero:result;
        }

        private static bool HasSingleAppWindow(IntPtr window)
        {
            // UI Automation and the exact-thread CLI queue do not depend on mouse focus.
            // Still require a unique, nonminimized signed app window; every caller checks
            // the selected persisted route and active pane/actual composer separately.
            // Foreground remains best-effort for showing/restoring the window, not a
            // delivery identity requirement, so focus in a different app cannot veto it.
            return window != IntPtr.Zero && window == UniqueWindow() && !Interop.IsIconic(window);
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

        internal static bool IsEmptyStructure(int count, bool textChild, string childClass, bool directParent)
        {
            return count == 1 && textChild && directParent &&
                string.Equals(childClass, "ProseMirror-trailingBreak", StringComparison.Ordinal);
        }

        private static bool HasStructuralBlank(AutomationElement edit)
        {
            // An empty ProseMirror has a single trailingBreak. A missing marker,
            // more descendants or unknown text/image nodes are not a blank proof.
            var descendants = edit.FindAll(TreeScope.Descendants, Condition.TrueCondition);
            if (descendants.Count != 1) return false;
            AutomationElement child = descendants[0];
            return IsEmptyStructure(descendants.Count, child.Current.ControlType == ControlType.Text,
                child.Current.ClassName, Same(TreeWalker.ControlViewWalker.GetParent(child), edit));
        }

        internal static Condition BlankValueCondition(bool structuralBlank)
        {
            // Search the exact same finite allowlist in one UIA provider call, rather than
            // repeating a potentially expensive cross-process tree walk for each language.
            // No localized placeholder may match unless the structure is independently blank.
            var values=new List<Condition>{new PropertyCondition(ValuePatternIdentifiers.ValueProperty,"")};
            if(structuralBlank)foreach(string label in EmptyLabels)
                values.Add(new PropertyCondition(ValuePatternIdentifiers.ValueProperty,label));
            Condition value=values.Count==1?values[0]:new OrCondition(values.ToArray());
            return new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit),value);
        }

        internal static bool ProviderValueMatchesBlank(AutomationElement group,AutomationElement edit,bool structuralBlank)
        {
            // Exact provider-side string equality; never retrieve/store/log a user's draft.
            var matches=group.FindAll(TreeScope.Descendants,BlankValueCondition(structuralBlank));
            foreach(AutomationElement match in matches)if(Same(match,edit))return true;
            return false;
        }

        private static bool ConfirmValueBlank(AutomationElement group, AutomationElement edit, bool structuralBlank, out bool supported)
        {
            object pattern;
            supported = edit.TryGetCurrentPattern(ValuePattern.Pattern, out pattern);
            if (!supported || ((ValuePattern)pattern).Current.IsReadOnly) return false;
            if(ProviderValueMatchesBlank(group,edit,structuralBlank))return true;
            // Keep the existing narrowly scoped one-character padding proof.
            return structuralBlank&&IsVerifiedPaddingValue(((ValuePattern)pattern).Current.Value,structuralBlank);
        }

        internal static bool IsVerifiedPaddingValue(string value,bool structuralBlank)
        {
            return structuralBlank && value != null && value.Length == 1 && char.IsWhiteSpace(value[0]);
        }

        internal static bool IsKnownToolbarGlyph(string cls, bool directGroup, bool verifiedToolbarParent, bool smallAndBelowEditor)
        {
            return smallAndBelowEditor &&
                ((directGroup && string.Equals(cls, "icon-xs inline-flex items-center justify-center align-middle text-codex-description", StringComparison.Ordinal)) ||
                 (verifiedToolbarParent && string.Equals(cls, "icon-leading text-default", StringComparison.Ordinal)));
        }

        private static bool SmallToolbarGlyph(AutomationElement image, AutomationElement group, AutomationElement edit)
        {
            string cls = image.Current.ClassName;
            var r = image.Current.BoundingRectangle;
            var editorRect = edit.Current.BoundingRectangle;
            var groupRect = group.Current.BoundingRectangle;
            if (r.IsEmpty || editorRect.IsEmpty || groupRect.IsEmpty ||
                double.IsNaN(r.Width) || double.IsNaN(r.Height) || double.IsInfinity(r.Width) || double.IsInfinity(r.Height) ||
                r.Width <= 0 || r.Height <= 0 || r.Width > 24 || r.Height > 24 ||
                r.Top < editorRect.Bottom - 2 || r.Left < groupRect.Left || r.Right > groupRect.Right + 2 || r.Bottom > groupRect.Bottom + 2) return false;
            var walker = TreeWalker.ControlViewWalker;
            AutomationElement parent = walker.GetParent(image);
            if (IsKnownToolbarGlyph(cls, Same(parent, group), false, true)) return true;
            if (!string.Equals(cls, "icon-leading text-default", StringComparison.Ordinal) || parent == null ||
                parent.Current.ControlType != ControlType.Button || !HasClassToken(parent.Current.ClassName, "h-token-button-composer") ||
                !HasClassToken(parent.Current.ClassName, "aspect-square")) return false;
            // The known 16px toolbar glyph is inside a small composer button,
            // sometimes via a single Group wrapper; never ignore attachment images.
            var buttonRect = parent.Current.BoundingRectangle;
            if (buttonRect.IsEmpty || buttonRect.Width > 40 || buttonRect.Height > 40 || buttonRect.Width <= 0 || buttonRect.Height <= 0) return false;
            AutomationElement ancestor = walker.GetParent(parent);
            bool parentVerified = Same(ancestor, group) || (ancestor != null && ancestor.Current.ControlType == ControlType.Group && Same(walker.GetParent(ancestor), group));
            return IsKnownToolbarGlyph(cls, false, parentVerified, true);
        }

        internal static bool IsPossibleAttachmentControl(string name,string cls,bool button)
        {
            foreach (string token in new[]{"attachment-chip","attachment-preview","attachment-item","file-chip","file-preview","file-attachment","composer-attachment"})
                if (HasClassToken(cls,token)) return true;
            if (!button || string.IsNullOrEmpty(name)) return false;
            foreach (string prefix in new[]{"Remove ","Удалить ","Видалити ","Вилучити ","Eliminar ","Remover ","Entfernen ","Supprimer ","Retirer "})
                if (name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static void ComposerContent(AutomationElement group, AutomationElement edit, out bool progress, out bool unknownAttachment)
        {
            progress = false; unknownAttachment = false;
            foreach (AutomationElement child in group.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                if (IsPossibleAttachmentControl(child.Current.Name,child.Current.ClassName,child.Current.ControlType == ControlType.Button)) unknownAttachment = true;
                if (child.Current.IsOffscreen) continue;
                if (child.Current.ControlType == ControlType.ProgressBar) progress = true;
                if (child.Current.ControlType == ControlType.Image && !SmallToolbarGlyph(child, group, edit)) unknownAttachment = true;

            }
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

        // The current desktop embeds the editor in a dedicated scroll frame, with
        // the primary action a direct sibling of that frame in a display:contents
        // group. Only accept this exact bounded topology, never search the transcript.
        internal static bool IsSplitComposerScope(string frameClass, string scopeClass, string paneClass)
        {
            return string.Equals(scopeClass, "contents", StringComparison.Ordinal) &&
                IsThreadPaneClass(paneClass) &&
                HasClassToken(frameClass, "text-size-chat") &&
                HasClassToken(frameClass, "overflow-y-auto") &&
                HasClassToken(frameClass, "vertical-scroll-fade-mask") &&
                HasClassToken(frameClass, "scrollbar-on-hover") &&
                HasClassPrefixToken(frameClass, "RichTextInput-") &&
                HasClassPrefixToken(frameClass, "composer-");
        }

        private static bool HasClassPrefixToken(string classes, string prefix)
        {
            if (string.IsNullOrEmpty(classes)) return false;
            foreach (string part in classes.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
                if (part.Length > prefix.Length && part.StartsWith(prefix, StringComparison.Ordinal)) return true;
            return false;
        }

        private static int CountPrimary(AutomationElement group, out AutomationElement primary)
        {
            primary = null;
            int count = 0;
            var buttons = group.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            foreach (AutomationElement b in buttons)
                if (IsPrimary(b)) { count++; primary = b; }
            return count;
        }

        // Read-only structural probe. Other route, title, action, draft, quota and
        // receipt checks remain at their original call sites and are not bypassed.
        internal static bool TryGetComposerScope(AutomationElement edit, out AutomationElement group, out AutomationElement primary, out bool split)
        {
            primary = null; group = null; split = false;
            if (edit == null || !InThreadPane(edit)) return false;
            var walker = TreeWalker.ControlViewWalker;
            var inner = walker.GetParent(edit);
            if (inner == null || inner.Current.ControlType != ControlType.Group) return false;
            int count = CountPrimary(inner, out primary);
            if (count != 0)
            {
                if (count != 1 || primary == null || !Same(walker.GetParent(primary), inner)) return false;
                group = inner; return true;
            }
            var scope = walker.GetParent(inner);
            if (scope == null || scope.Current.ControlType != ControlType.Group) return false;
            var pane = walker.GetParent(scope);
            if (pane == null || pane.Current.ControlType != ControlType.Group ||
                !IsSplitComposerScope(inner.Current.ClassName, scope.Current.ClassName, pane.Current.ClassName)) return false;
            var edits = scope.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
            int visibleEditors = 0;
            foreach (AutomationElement candidate in edits)
                if (!candidate.Current.IsOffscreen && candidate.Current.IsEnabled && HasClassToken(candidate.Current.ClassName, "ProseMirror"))
                { if (!Same(candidate, edit)) return false; visibleEditors++; }
            if (visibleEditors != 1 || CountPrimary(scope, out primary) != 1 || primary == null ||
                !Same(walker.GetParent(primary), scope)) return false;
            group = scope; split = true; return true;
        }

        private static DraftState Composer(DraftTarget target, bool storedDraft, out AutomationElement button)
        {
            button = null;
            target.WaitingForComposer = false;
            target.DiagnosticReason="WindowNotVerified";
            target.FailureReason = Loc.T("Окно Codex не подтверждено", "Codex window is not verified", "Вікно Codex не підтверджено");
            if (!HasSingleAppWindow(target.Window)) return DraftState.Unknown;
            try
            {
                target.DiagnosticReason="ComposerNotUnique";
                target.FailureReason = Loc.T("Редактор сообщения не найден однозначно", "Message composer is not unique", "Редактор повідомлення не знайдено однозначно");
                var win = AutomationElement.FromHandle(target.Window);
                var edits = win.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
                AutomationElement edit = null;
                foreach (AutomationElement e in edits)
                    if (!e.Current.IsOffscreen && e.Current.IsEnabled && HasClassToken(e.Current.ClassName, "ProseMirror"))
                    { if (edit != null) return DraftState.Unknown; edit = e; }
                if (edit == null || !InThreadPane(edit)) return DraftState.Unknown;
                target.DiagnosticReason="ActiveChatNotVerified";
                target.FailureReason = Loc.T("Активный чат не подтверждён интерфейсом", "Active chat is not verified by the interface", "Активний чат не підтверджено інтерфейсом");
                if (!TitleInHeader(edit, target.Title) && !ActiveSidebarTitle(target.Window, target.Title)) return DraftState.Unknown;
                target.DiagnosticReason="SendActionNotUnique";
                target.FailureReason = Loc.T("Кнопка отправки не найдена однозначно", "Send button is not unique", "Кнопку надсилання не знайдено однозначно");

                AutomationElement group, primary;
                bool split;
                if (!TryGetComposerScope(edit, out group, out primary, out split)) return DraftState.Unknown;
                const int primaryCount = 1; // unique and directly owned by the verified composer scope
                ComposerAction action = PrimaryAction(primary.Current.Name);
                bool enabled = primary.Current.IsEnabled;
                object invoke;
                bool invokable = action == ComposerAction.Send && primary.TryGetCurrentPattern(InvokePattern.Pattern, out invoke);
                bool progress, unknownAttachment;
                ComposerContent(group, edit, out progress, out unknownAttachment);
                bool structuralBlank = false, verifiedValueBlank = false, boundedTextBlank = false;
                if (!progress && !unknownAttachment && !storedDraft && (action == ComposerAction.VoicePlaceholder || action == ComposerAction.Unknown || !enabled))
                {
                    structuralBlank = HasStructuralBlank(edit);
                    bool valueSupported;
                    verifiedValueBlank = ConfirmValueBlank(group, edit, structuralBlank, out valueSupported);
                    // Do not contradict a supported, nonblank ValuePattern with
                    // TextPattern alone. If ValuePattern is absent, preserve the
                    // old bounded whitespace proof for a disabled real Send.
                    if (action == ComposerAction.Send && (!valueSupported || (verifiedValueBlank && !structuralBlank)))
                        boundedTextBlank = ConfirmBlank(edit);
                }
                bool waiting;
                DraftState state = ClassifyComposer(action, primaryCount, true, enabled, invokable, storedDraft,
                    boundedTextBlank, verifiedValueBlank, structuralBlank, unknownAttachment, progress, out waiting);
                target.WaitingForComposer = waiting;
                if (state == DraftState.Occupied) button = primary; // only actual enabled Send, never voice
                if (state != DraftState.Unknown) { target.DiagnosticReason="Verified"; target.FailureReason = null; return state; }
                if (waiting)
                {
                    target.DiagnosticReason=progress?"ComposerBusy":storedDraft||unknownAttachment?"DraftOrAttachmentNotReady":"ComposerNotVerified";
                    if (progress) target.FailureReason = Loc.T("Редактор ещё выполняет операцию; ожидаем готовность отправки", "Composer has an operation in progress; waiting for Send readiness", "Редактор ще виконує операцію; очікуємо готовність надсилання");
                    else if (storedDraft || unknownAttachment) target.FailureReason = Loc.T("Черновик или вложение пока не готово к отправке", "Draft or attachment is not ready to send yet", "Чернетка або вкладення ще не готові до надсилання");
                    else target.FailureReason = Loc.T("Пустой редактор или готовая отправка пока не подтверждены", "Empty composer or ready Send is not verified yet", "Порожній редактор або готове надсилання ще не підтверджено");
                }
                return DraftState.Unknown;
            }
            catch { button = null; return DraftState.Unknown; }
        }

        private static string Scope(string owner) { return "electron-owner-atoms:" + owner; }

        private static bool ReadState(DraftTarget target, out bool routeMatches, out bool storedDraft, bool initialize)
        {
            routeMatches = false; storedDraft = true;
            if (target.DatabaseIdentity!=null && !string.Equals(target.DatabaseIdentity,PhysicalDatabaseIdentity(target.Database),StringComparison.OrdinalIgnoreCase))
            {
                target.DiagnosticReason="D09"; target.FailureReason=Loc.T("Файл состояния Codex изменился [D09]","Codex state file changed [D09]","Файл стану Codex змінився [D09]");
                return false;
            }
            if (!File.Exists(target.Database))
            {
                target.DiagnosticReason="D02"; target.FailureReason=Loc.T("База состояния Codex не найдена [D02]","Codex state database not found [D02]","Базу стану Codex не знайдено [D02]");
                return false;
            }
            try
            {
                target.DiagnosticReason="D03"; target.FailureReason=Loc.T("Не удалось открыть базу состояния Codex [D03]","Could not open Codex state database [D03]","Не вдалося відкрити базу стану Codex [D03]");
                using (var db = new ReadDatabase(target.Database))
                {
                    target.DiagnosticReason="D04"; target.FailureReason=Loc.T("Владелец текущего окна Codex не подтверждён [D04]","Current Codex window owner not verified [D04]","Власника поточного вікна Codex не підтверджено [D04]");
                    string owner = Serializer().DeserializeObject(db.Query("SELECT value FROM settings WHERE scope='global' AND key='electron-renderer-content-owner' LIMIT 2") ?? "null") as string;
                    if (owner == null || owner.Length != 64) return false;
                    foreach (char ch in owner) if (!Uri.IsHexDigit(ch)) return false;
                    string scope = Scope(owner);
                    target.DiagnosticReason="D05"; target.FailureReason=Loc.T("Идентификатор выбранного чата не подтверждён [D05]","Selected chat identity not verified [D05]","Ідентифікатор вибраного чату не підтверджено [D05]");
                    string mapping = db.Query("SELECT value FROM settings WHERE scope=?1 AND key=?2 LIMIT 2", scope, "thread-client-id-v1:local%3A" + target.ThreadId);
                    string alias = Serializer().DeserializeObject(mapping ?? "null") as string;
                    if (mapping != null && !IsThreadAlias(alias, target.ThreadId)) return false;
                    if (mapping != null && db.Query("SELECT count(*) FROM settings WHERE scope=?1 AND key LIKE 'thread-client-id-v1:local%' AND value=?2", scope, mapping) != "1") return false;
                    if (!initialize && (!string.Equals(owner, target.Owner, StringComparison.Ordinal) || !string.Equals(alias, target.Alias, StringComparison.Ordinal))) return false;
                    target.Owner = owner; target.Alias = alias;
                    target.DiagnosticReason="D06"; target.FailureReason=Loc.T("Маршрут рабочего чата не найден [D06]","Desktop chat route not found [D06]","Маршрут робочого чату не знайдено [D06]");
                    string route = db.Query("SELECT value FROM settings WHERE scope=?1 AND key='desktop-last-route-v1' LIMIT 2", scope);
                    if (Route(route) == null) return false;
                    routeMatches = RouteMatches(route, target.ThreadId, alias);
                    // Project metadata only: do not retrieve prompt documents, attachment names or content.
                    const string keys = " AND key IN ('composer-prompt-drafts-v1','composer-prompt-drafts-v2','composer-retained-documents-v1')";
                    target.DiagnosticReason="D07"; target.FailureReason=Loc.T("Метаданные черновика не подтверждены [D07]","Draft metadata not verified [D07]","Метадані чернетки не підтверджено [D07]");
                    try
                    {
                        string malformed = db.Query("SELECT count(*) FROM settings WHERE (scope='atom' OR scope=?1)" + keys + " AND CASE WHEN json_valid(value) THEN json_type(value)<>'object' ELSE 1 END", scope);
                        if (malformed != "0") return false;
                        string count = db.Query("SELECT count(*) FROM settings,json_each(settings.value) d WHERE (settings.scope='atom' OR settings.scope=?1) AND settings.key IN ('composer-prompt-drafts-v1','composer-prompt-drafts-v2','composer-retained-documents-v1') AND (instr(lower(CAST(d.key AS TEXT)),lower(?2))>0 OR (?3<>'' AND instr(lower(CAST(d.key AS TEXT)),lower(?3))>0) OR settings.key='composer-retained-documents-v1')", scope, target.ThreadId, alias ?? "");
                        storedDraft = count != "0";
                    }
                    catch (IOException)
                    {
                        // Older system SQLite builds may not have JSON functions.
                        // Only prove no stored draft if ALL relevant metadata rows are missing
                        // or exactly empty maps; any other value blocks configured fallback.
                        // Native positively identified Send can still submit a real draft.
                        string nonempty=db.Query("SELECT count(*) FROM settings WHERE (scope='atom' OR scope=?1)" + keys +
                            " AND (value IS NULL OR typeof(value)<>'text' OR trim(value)<>'{}')",scope);
                        storedDraft=nonempty!="0";
                    }
                    return db.Query("SELECT value FROM settings WHERE scope='global' AND key='electron-renderer-content-owner' LIMIT 2") == Serializer().Serialize(owner);
                }
            }
            catch { return false; }
        }

        internal static bool IsThreadUnderHome(string filePath,string home)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(home)) return false;
                string path=Path.GetFullPath(filePath);
                string root=Path.GetFullPath(home).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
                if (!path.StartsWith(root+"sessions"+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) &&
                    !path.StartsWith(root+"archived_sessions"+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) return false;
                // The queue chooses the nearest sessions ancestor; its home must agree exactly.
                var dir=new FileInfo(path).Directory;
                while (dir!=null)
                {
                    if (dir.Name.Equals("sessions",StringComparison.OrdinalIgnoreCase) || dir.Name.Equals("archived_sessions",StringComparison.OrdinalIgnoreCase))
                        return dir.Parent!=null && string.Equals(dir.Parent.FullName.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,root,StringComparison.OrdinalIgnoreCase);
                    dir=dir.Parent;
                }
                return false;
            }
            catch { return false; }
        }

        private static string PhysicalDatabaseIdentity(string path)
        {
            try
            {
                using (var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                {
                    NativeFileIdentity info;
                    if (!GetFileInformationByHandle(f.SafeFileHandle,out info) || (info.IndexHigh==0 && info.IndexLow==0)) return null;
                    return info.VolumeSerial.ToString("X8")+":"+info.IndexHigh.ToString("X8")+":"+info.IndexLow.ToString("X8");
                }
            }
            catch { return null; }
        }

        internal static bool IsOnlyKnownDatabase(string selected,IEnumerable<string> databases)
        {
            if (string.IsNullOrEmpty(selected) || databases==null) return false;
            var distinct=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string item in databases)
            {
                if (string.IsNullOrEmpty(item)) return false;
                distinct.Add(item);
            }
            return distinct.Count==1 && distinct.Contains(selected);
        }

        private static bool ResolveSelectedDatabase(ThreadInfo ti,IEnumerable<string> knownHomes,DraftTarget target)
        {
            string home=CodexMonitor.ThreadHome(ti);
            if (!IsThreadUnderHome(ti.FilePath,home)) return false;
            string defaultHome=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
            string db=Path.Combine(home,".codex-global-state.sqlite");
            string identity=PhysicalDatabaseIdentity(db);
            if (identity==null) return false;
            var homes=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (knownHomes!=null) foreach(string h in knownHomes)
                if (!string.IsNullOrWhiteSpace(h)) homes.Add(Path.GetFullPath(h).TrimEnd(Path.DirectorySeparatorChar));
            homes.Add(Path.GetFullPath(defaultHome).TrimEnd(Path.DirectorySeparatorChar));
            // The chosen file must belong to a home actually discovered by the monitor.
            if (!homes.Contains(Path.GetFullPath(home).TrimEnd(Path.DirectorySeparatorChar))) return false;
            var identities=new List<string>();
            foreach(string h in homes)
            {
                string p=Path.Combine(h,".codex-global-state.sqlite");
                if (File.Exists(p)) identities.Add(PhysicalDatabaseIdentity(p));
            }
            target.Database=db;
            target.DatabaseIdentity=identity;
            // Junctions to another drive resolve to the same actual DB. An independently
            // discovered single state DB also works. If multiple desktop profiles exist, a
            // every home must prove a route transition caused by opening the exact thread.
            target.RequiresRouteTransition=!IsOnlyKnownDatabase(identity,identities);
            return true;
        }

        internal static DraftTarget Probe(ThreadInfo ti, Action<string> log, bool manual = false, IEnumerable<string> knownHomes = null,DispatchTiming timing=null)
        {
            var target = new DraftTarget { State = DraftState.Unknown, DiagnosticReason="InvalidChat", FailureReason = Loc.T("Неверный или неподдерживаемый чат", "Invalid or unsupported chat", "Неправильний або непідтримуваний чат") };
            Guid id;
            if (ti == null || !Guid.TryParseExact(ti.Id, "D", out id) || string.IsNullOrEmpty(ti.FilePath)) return target;
            try
            {
                if (!ResolveSelectedDatabase(ti,knownHomes,target))
                { target.DiagnosticReason="D01"; target.FailureReason=Loc.T("В найденной папке чата не подтверждена база состояния Codex [D01]","Chat home has no verified Codex state database [D01]","У знайденій папці чату не підтверджено базу стану Codex [D01]"); return target; }
                target.ThreadId = id.ToString("D"); target.Title = ti.Title;
                string suffix = " \u00b7 " + target.ThreadId.Substring(0, 8);
                if (!string.IsNullOrEmpty(target.Title) && target.Title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    target.Title = target.Title.Substring(0, target.Title.Length - suffix.Length);
                // Input timestamps are solely for best-effort restoration of the previous window.
                // Ordinary mouse/keyboard activity is not a dispatch condition. Exact selected
                // route, current page and composer identity are checked again at submission.
                target.HasInputStamp = TryInputStamp(out target.InputStamp);
                bool routeMatches, storedDraft;
                target.DiagnosticReason="ChatStateUnreadable";
                target.FailureReason = Loc.T("Не удалось прочитать состояние рабочего чата", "Could not read the desktop chat state", "Не вдалося прочитати стан робочого чату");
                if (!ReadState(target, out routeMatches, out storedDraft, true)) return target;
                if (target.RequiresRouteTransition && routeMatches)
                {
                    target.DiagnosticReason="D08"; target.FailureReason=Loc.T("Найдено несколько профилей Codex: выберите другой чат, затем повторите [D08]","Several Codex profiles found: open another chat, then retry [D08]","Знайдено кілька профілів Codex: відкрийте інший чат і повторіть [D08]");
                    return target;
                }
                target.PreviousWindow = Interop.GetForegroundWindow();
                target.DiagnosticReason="WindowNotUnique";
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
                    target.DiagnosticReason="ChatNotOpened";
                    target.FailureReason = Loc.T("Выбранный чат не открылся", "Selected chat did not open", "Вибраний чат не відкрився");
                    target.WindowTouched = true;
                    bool coldStart = target.Window == IntPtr.Zero;
                    if(timing!=null)timing.Mark(DispatchPhase.NavigationRequested);
                    if (!CodexMonitor.OpenThreadDeepLink(target.ThreadId)) return target;
                    bool sawWindow=false;
                    int stable = 0;
                    for (int i = 0; i < (coldStart ? 125 : 75); i++) // allow up to 25s for a cold app launch
                    {
                        Thread.Sleep(200);
                        IntPtr current = UniqueWindow();
                        if(current==IntPtr.Zero&&target.Window==IntPtr.Zero){stable=0;continue;}
                        if(current!=IntPtr.Zero&&!sawWindow){sawWindow=true;if(timing!=null)timing.Mark(DispatchPhase.WindowDetected);}
                        if (!ReadState(target, out routeMatches, out storedDraft, false)) { stable = 0; continue; }
                        if (target.Window != IntPtr.Zero && current != target.Window) return target;
                        if (current != IntPtr.Zero) target.Window = current;
                        if (!routeMatches || target.Window == IntPtr.Zero || current != target.Window) { stable = 0; continue; }
                        if (++stable >= 4) break;
                    }
                    if (stable < 4) return target;
                    target.RouteChanged = !previousRouteMatches;
                    target.RouteTransitionProven = target.RouteChanged;
                }
                // Exact composer is verified twice below; no fixed wait on an already-open chat.
                target.DiagnosticReason="RouteNotVerified";
                target.FailureReason = Loc.T("Маршрут выбранного чата не подтверждён", "Selected chat route is not verified", "Маршрут вибраного чату не підтверджено");
                if (!ReadState(target, out routeMatches, out storedDraft, false) || !routeMatches) return target;
                if(timing!=null)timing.Mark(DispatchPhase.RouteVerified);
                // Fast path: exact selected composer already stable, do not move or maximize.
                if (HasSingleAppWindow(target.Window))
                {
                    AutomationElement firstButton, secondButton;
                    DraftState first=Composer(target,storedDraft,out firstButton);
                    if(timing!=null)timing.Mark(DispatchPhase.ComposerFirst);
                    if (first!=DraftState.Unknown)
                    {
                        Thread.Sleep(125);
                        if (ReadState(target,out routeMatches,out storedDraft,false) && routeMatches && HasSingleAppWindow(target.Window))
                        {
                            DraftState second=Composer(target,storedDraft,out secondButton);
                            if (first==second && (second==DraftState.Empty || Same(firstButton,secondButton)) &&
                                ReadState(target,out routeMatches,out storedDraft,false) && routeMatches &&
                                (second!=DraftState.Empty || !storedDraft) && HasSingleAppWindow(target.Window))
                            { target.State=second; if(timing!=null)timing.Mark(DispatchPhase.ComposerVerified); return target; }
                        }
                    }
                }
                // Maximize the exact positively identified Codex window for a consistent composer layout.
                // Do not maximize an unrelated foreground window.
                if (target.Window == IntPtr.Zero || UniqueWindow() != target.Window) return target;
                WindowPlacement beforeMaximize;
                if (!TryPlacement(target.Window, out beforeMaximize)) return target;
                target.DiagnosticReason="WindowNotActivated";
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
                    Thread.Sleep(200);
                    WindowPlacement currentPlacement;
                    if (Interop.GetForegroundWindow() != target.Window && i == 3 &&
                        ReadState(target, out routeMatches, out storedDraft, false) && routeMatches) AcquireForeground(target);
                    if (!HasSingleAppWindow(target.Window) || !TryPlacement(target.Window, out currentPlacement) ||
                        currentPlacement.ShowCommand != 3 || !ReadState(target, out routeMatches, out storedDraft, false) || !routeMatches)
                    { layoutStable = 0; continue; }
                    if (++layoutStable >= 3) break;
                }
                if (layoutStable < 3) return target;
                if(timing!=null)timing.Mark(DispatchPhase.LayoutReady);
                // The renderer can briefly swap the voice CTA and native Send
                // while loading an edit or attachment. Poll only the same proven
                // target for a short budget, and require two stable observations.
                DraftState previousState = DraftState.Unknown;
                AutomationElement previousButton = null;
                int stableComposer = 0;
                for (int i = 0; i < 10; i++)
                {
                    if (!ReadState(target, out routeMatches, out storedDraft, false) || !routeMatches || !HasSingleAppWindow(target.Window))
                    {
                        target.WaitingForComposer = false;
                        target.DiagnosticReason="ChatChanged";
                        target.FailureReason = Loc.T("Выбранный чат изменился", "Selected chat changed", "Вибраний чат змінився");
                        return target;
                    }
                    AutomationElement button;
                    DraftState state = Composer(target, storedDraft, out button);
                    if (state == DraftState.Unknown)
                    {
                        stableComposer = 0; previousState = DraftState.Unknown; previousButton = null;
                        if (!target.WaitingForComposer) return target;
                    }
                    else
                    {
                        bool same = state == previousState && (state == DraftState.Empty || Same(button, previousButton));
                        stableComposer = same ? stableComposer + 1 : 1;
                        previousState = state; previousButton = button;
                        if (stableComposer >= 2 && ReadState(target, out routeMatches, out storedDraft, false) && routeMatches &&
                            (state != DraftState.Empty || !storedDraft) && HasSingleAppWindow(target.Window))
                        { target.State = state; if(timing!=null)timing.Mark(DispatchPhase.ComposerVerified); return target; }
                    }
                    if (i < 9) Thread.Sleep(200);
                }
                target.WaitingForComposer = true;
                if (string.IsNullOrEmpty(target.FailureReason)) target.FailureReason = Loc.T("Черновик или редактор пока не готов к отправке; ожидаем безопасное состояние",
                    "Draft or composer is not ready to send yet; waiting for a verified state",
                    "Чернетка або редактор ще не готові до надсилання; очікуємо підтверджений стан");
                return target;
            }
            catch { return target; }
        }

        internal static bool Verify(DraftTarget target, DraftState expectedState)
        {
            if (target == null || expectedState == DraftState.Unknown || target.State != expectedState || (target.RequiresRouteTransition && !target.RouteTransitionProven)) return false;
            bool route, stored;
            AutomationElement button;
            return ReadState(target, out route, out stored, false) && route && Composer(target, stored, out button) == expectedState &&
                ReadState(target, out route, out stored, false) && route &&
                (expectedState != DraftState.Empty || !stored) && HasSingleAppWindow(target.Window);
        }

        internal static QueueSubmission TryInvoke(DraftTarget target, Func<Action, bool> authorize, Action<string> log,DispatchTiming timing=null)
        {
            if (target == null || authorize == null || target.State != DraftState.Occupied || (target.RequiresRouteTransition && !target.RouteTransitionProven)) return QueueSubmission.NotSubmitted;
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
                    if (button == null || !IsSend(button) || !button.TryGetCurrentPattern(InvokePattern.Pattern, out pattern) || !button.Current.IsEnabled ||
                        !ReadState(target, out route, out stored, false) || !route || !HasSingleAppWindow(target.Window) ||
                        !IsSend(button) || !button.Current.IsEnabled) return;
                    attempted = true;
                    if(timing!=null)timing.Mark(DispatchPhase.NativeSend);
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
        internal sealed class ReadDatabase : IDisposable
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
