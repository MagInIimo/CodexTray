using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CodexTray
{
    public static class Program
    {
        private const string MutexName = "Local\\CodexTray_SingleInstance_v1";
        private const string ExitEventName = "Local\\CodexTray_ExitSignal_v1";

        [STAThread]
        public static int Main(string[] args)
        {
            try { Interop.SetProcessDpiAwarenessContext(Interop.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); } catch { }

            bool portable = false;
            bool isStartup = false;
            if (args != null && args.Length > 0)
            {
                string cmd = args[0].ToLowerInvariant();
                if (cmd == "--gen-icon" && args.Length >= 2)
                {
                    IconGenerator.Generate(args[1]);
                    return 0;
                }
                if ((cmd == "--preview" || cmd == "--preview-local-pet") && args.Length >= 2)
                {
                    return RenderPreviews(args[1], cmd == "--preview-local-pet");
                }
                if (cmd == "--exit")
                {
                    return SignalExistingExit();
                }
                if (cmd == "--check-update")
                {
                    string tag, url;
                    bool hasUpd = UpdateChecker.TryCheckLatest(out tag, out url);
                    Console.WriteLine("Current: v" + UpdateChecker.GetCurrentVersionString() + " | Update: " + hasUpd + (hasUpd ? (" | " + tag) : ""));
                    return 0;
                }
                if (cmd == "--diag")
                {
                    AppConfig cfg = AppConfig.Load();
                    Loc.SetLanguage(cfg.Language);
                    CodexMonitor m = new CodexMonitor();
                    CodexSnapshot s = m.Poll(cfg, true);
                    Console.WriteLine("HasRateLimits=" + s.HasRateLimits + " Rem5h=" + Math.Round(s.Remaining5hPct) + "% Rem7d=" + Math.Round(s.RemainingWeeklyPct) + "% Threads=" + s.Threads.Count);
                    if (s.Reset5hEpoch.HasValue)
                        Console.WriteLine("Reset5h=" + CodexMonitor.EpochToLocal(s.Reset5hEpoch.Value).ToString("yyyy-MM-dd HH:mm:ss"));
                    return 0;
                }
                if (cmd == "--uninstall")
                {
                    Loc.SetLanguage(AppConfig.Load().Language);
                    SelfSetup.UninstallAndExit(null);
                    return 0;
                }
                if (cmd == "--install-silent")
                {
                    return SelfSetup.RunInstallSilent();
                }
                if (cmd == "--setup")
                {
                    Loc.SetLanguage(AppConfig.Load().Language);
                    return SelfSetup.RunSetupGui();
                }
                if (cmd == "--startup")
                {
                    isStartup = true;
                    if (!Interop.IsAutostartEnabled()) return 0;
                }
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--portable", StringComparison.OrdinalIgnoreCase))
                        portable = true;
                }
            }

            // First launch from Downloads / anywhere outside install dir: offer clean self-install (like TempTray!)
            if (!portable && !isStartup && SelfSetup.NeedsSelfInstall())
            {
                Loc.SetLanguage(AppConfig.Load().Language);
                return SelfSetup.RunSetupGui();
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew) return 0;
                CodexTrayApp app = new CodexTrayApp();
                return app.Run();
            }
        }

        private static int SignalExistingExit()
        {
            try
            {
                EventWaitHandle ev;
                if (EventWaitHandle.TryOpenExisting(ExitEventName, out ev)) { ev.Set(); ev.Close(); }
            }
            catch { }
            return 0;
        }

        private static int RenderPreviews(string outDir, bool localPet)
        {
            Directory.CreateDirectory(outDir);
            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            // Fixtures only: no user configuration, send transports, polling, or real chat logs.
            // Explicit local-pet mode is solely for private preview and may read the current pet.
            CodexPetInfo currentPet = null;
            if (localPet)
                try { currentPet = CodexPet.GetCurrent(); } catch { }
            string[] languages = { "ru", "en", "uk" };
            foreach (string language in languages)
            {
                Loc.SetLanguage(language);
                RenderPopupPreview(outDir, language, false, false, localPet, currentPet);
                RenderPopupPreview(outDir, language, true, false, localPet, currentPet);
                RenderPopupPreview(outDir, language, true, true, localPet, currentPet);
            }

            // Support dialog RU & EN
            Loc.SetLanguage("ru");
            SaveElementPng((FrameworkElement)PopupWindow.BuildSupportDialogContent(false, null), 486, 0, Path.Combine(outDir, "support_dialog.png"));
            Loc.SetLanguage("en");
            SaveElementPng((FrameworkElement)PopupWindow.BuildSupportDialogContent(false, null), 486, 0, Path.Combine(outDir, "support_dialog_en.png"));

            AppConfig cfg = new AppConfig { MemoryOnly = true };
            CodexSnapshot snap = CreatePreviewSnapshot();
            SavePillPreview(cfg, snap, WidgetLayoutMode.Horizontal, Path.Combine(outDir, "widget_horizontal.png"));
            SavePillPreview(cfg, snap, WidgetLayoutMode.Stacked, Path.Combine(outDir, "widget_stacked.png"));
            SavePillPreview(cfg, snap, WidgetLayoutMode.Compact, Path.Combine(outDir, "widget_compact.png"));

            return 0;
        }

        private static CodexSnapshot CreatePreviewSnapshot()
        {
            long now = CodexMonitor.NowEpoch();
            CodexSnapshot snap = new CodexSnapshot();
            snap.HasRateLimits = true;
            snap.HasPrimaryQuota = true;
            snap.HasSecondaryQuota = true;
            snap.OrdinaryUsageAllowed = true;
            snap.QuotaObservedEpoch = now;
            snap.SpendControlReached = false;
            snap.HasCredits = true;
            snap.UnlimitedCredits = false;
            snap.CreditBalance = 40m;
            snap.Used5hPct = 66;
            snap.Reset5hEpoch = now + 3 * 3600 + 38 * 60;
            snap.UsedWeeklyPct = 11;
            snap.ResetWeeklyEpoch = now + 6 * 86400;
            snap.PlanType = "plus";
            snap.EffectiveResetEpoch = snap.Reset5hEpoch;
            snap.AnySelectedLimit5h = true;
            snap.Remaining5hHistory = new float[] { 98, 94, 89, 86, 82, 75, 70, 65, 59, 53, 47, 41, 34 };
            snap.Threads.Add(new ThreadInfo
            {
                Id = "11111111-1111-1111-1111-111111111111",
                Title = Loc.T("Оптимизация кэша API", "Optimize API caching", "Оптимізація кешу API"),
                Project = "api-service", InProgress = true, State = ThreadStateKind.Working
            });
            snap.Threads.Add(new ThreadInfo
            {
                Id = "22222222-2222-2222-2222-222222222222",
                Title = Loc.T("Адаптивная панель управления", "Responsive dashboard UI", "Адаптивна панель керування"),
                Project = "web-app", HitLimit = true, RetryEpoch = snap.Reset5hEpoch, State = ThreadStateKind.Limit5h
            });
            snap.Threads.Add(new ThreadInfo
            {
                Id = "33333333-3333-3333-3333-333333333333",
                Title = Loc.T("Исправление миграции БД", "Fix database migration", "Виправлення міграції БД"),
                Project = "backend", State = ThreadStateKind.Completed
            });
            snap.Threads.Add(new ThreadInfo
            {
                Id = "44444444-4444-4444-4444-444444444444",
                Title = Loc.T("Проверка сборки", "Verify build", "Перевірка збірки"),
                Project = "desktop-app", State = ThreadStateKind.Idle
            });
            snap.Threads.Add(new ThreadInfo
            {
                Id = "55555555-5555-5555-5555-555555555555",
                Title = Loc.T("Обновление документации", "Update documentation", "Оновлення документації"),
                Project = "docs", State = ThreadStateKind.Completed
            });
            snap.ChatUsageStartEpoch = new DateTimeOffset(DateTime.Now.Date).ToUnixTimeSeconds();
            snap.ChatUsageEndEpoch = now + 1;
            snap.ChatUsageRows = ChatUsage.Calculate(new ChatUsageSample[]
            {
                new ChatUsageSample { ThreadId = snap.Threads[0].Id, EventId = "sample-1", UtcEpoch = now - 60, Tokens = 3500000 },
                new ChatUsageSample { ThreadId = snap.Threads[1].Id, EventId = "sample-2", UtcEpoch = now - 120, Tokens = 2000000 },
                new ChatUsageSample { ThreadId = snap.Threads[2].Id, EventId = "sample-3", UtcEpoch = now - 180, Tokens = 750000 }
            }, snap.ChatUsageStartEpoch.Value, snap.ChatUsageEndEpoch.Value, snap.Threads);
            snap.TotalObservedTokens = 6250000;
            snap.ChatUsagePartial = true;
            return snap;
        }

        private static void RenderPopupPreview(string outDir, string language, bool automation, bool individual,
            bool localPet, CodexPetInfo currentPet)
        {
            // Fresh config and window for every preview, including each message mode.
            var cfg = new AppConfig { MemoryOnly = true };
            cfg.Language = language;
            var snap = CreatePreviewSnapshot();
            cfg.SelectedThreadIds = new List<string> { snap.Threads[1].Id, snap.Threads[2].Id };
            cfg.UsePerChatMessages = individual;
            cfg.SetCommonMessage(Loc.T("Проверь последние изменения и запусти тесты.", "Review the latest changes and run the tests.", "Перевір останні зміни та запусти тести."));
            cfg.SetThreadMessage(snap.Threads[1].Id, Loc.T(
                "Продолжи работу над интерфейсом.\n\n1. Проверь адаптивность на мобильных экранах.\n2. Исправь проблемы с расположением элементов.\n3. Добавь проверку для кнопок и форм.\n4. Убедись, что навигация работает с клавиатуры.\n5. Проверь светлую и тёмную темы.\n\nЗапусти тесты и кратко опиши итог проверки.\nНе меняй остальную часть проекта.",
                "Continue working on the dashboard interface.\n\n1. Check responsive behaviour on mobile screens.\n2. Fix any layout problems.\n3. Add a check for buttons and forms.\n4. Make sure keyboard navigation works.\n5. Verify the light and dark themes.\n\nRun the tests and summarize the results.\nKeep the rest of the project unchanged.",
                "Продовж роботу над інтерфейсом.\n\n1. Перевір адаптивність на мобільних екранах.\n2. Виправ проблеми з розташуванням елементів.\n3. Додай перевірку кнопок і форм.\n4. Переконайся, що навігація працює з клавіатури.\n5. Перевір світлу та темну теми.\n\nЗапусти тести та коротко опиши результат.\nНе змінюй решту проєкту."));
            cfg.SetThreadMessage(snap.Threads[2].Id, Loc.T("Проверь миграцию и отчёт.", "Review the database migration and report.", "Перевір міграцію та звіт."));
            PopupWindow popup = new PopupWindow(cfg, false);
            // Deliberately show a generic preview pet, not a customer's selected local companion.
            popup.SetPetPreview(localPet ? currentPet : new CodexPetInfo
            {
                Id = "demo-preview",
                Name = Loc.T("Демо-питомец", "Demo pet", "Демо-улюбленець"),
                Icon = MakePreviewPetIcon()
            });
            popup.UpdateSnapshot(snap);
            if (automation) popup.SelectAutomationTab(true);
            string name = !automation ? (language == "ru" ? "popup_dark.png" : "popup_" + language + ".png")
                : "popup_" + (individual ? "individual_" : "auto_") + language + ".png";
            string popupPath = Path.Combine(outDir, name);
            SaveElementPng((FrameworkElement)popup.Content, 408, 0, popupPath);
            if (automation)
            {
                string suffix = individual ? language : "short_" + language;
                string editorPath = Path.Combine(outDir, "prompt_editor_" + suffix + ".png");
                string prompt = individual ? cfg.GetMessageForThread(snap.Threads[1].Id) : cfg.GetCommonMessage();
                double editorWidth = prompt.Length > 500 ? 650 : prompt.Length > 180 ? 540 : 440;
                int lines = 0;
                foreach (string line in prompt.Replace("\r", "").Split('\n')) lines += Math.Max(1, (line.Length + 69) / 70);
                double editorHeight = Math.Max(230, Math.Min(510, 145 + lines * 21));
                SaveElementPng(popup.BuildPromptEditorPreview(), editorWidth, editorHeight, editorPath);
                popup.OpenPromptEditorPreview(false);
                SaveElementPng((FrameworkElement)popup.Content, popup.Width, 0, Path.Combine(outDir, "side_editor_" + suffix + ".png"));
                popup.ClosePromptEditor(false);
                popup.OpenPromptEditorPreview(true);
                SaveElementPng((FrameworkElement)popup.Content, popup.Width, 0, Path.Combine(outDir, "side_editor_left_" + suffix + ".png"));
                popup.ClosePromptEditor(false);
            }
        }

        private static void ComposeSidePreview(string popupPath, string editorPath, string outPath)
        {
            using (var left = new System.Drawing.Bitmap(popupPath))
            using (var right = new System.Drawing.Bitmap(editorPath))
            using (var canvas = new System.Drawing.Bitmap(left.Width - 2 + right.Width, Math.Max(left.Height, 12 + right.Height)))
            {
                using (var graphics = System.Drawing.Graphics.FromImage(canvas))
                {
                    graphics.Clear(System.Drawing.Color.Transparent);
                    graphics.DrawImageUnscaled(left, 0, 0);
                    graphics.DrawImageUnscaled(right, left.Width - 2, 12);
                }
                canvas.Save(outPath, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        private static ImageSource MakePreviewPetIcon()
        {
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x33, 0xD4, 0xC5)), null,
                Geometry.Parse("M 2,12 L 3,2 10,7 Q 16,4 22,7 L 29,2 30,12 Q 34,29 16,30 Q -2,29 2,12 Z")));
            var ink = new SolidColorBrush(Color.FromRgb(0x15, 0x29, 0x36));
            group.Children.Add(new GeometryDrawing(ink, null, new EllipseGeometry(new Point(11, 17), 2, 2)));
            group.Children.Add(new GeometryDrawing(ink, null, new EllipseGeometry(new Point(21, 17), 2, 2)));
            group.Children.Add(new GeometryDrawing(null, new Pen(ink, 1.5), Geometry.Parse("M 12,22 Q 16,26 20,22")));
            var image = new DrawingImage(group);
            image.Freeze();
            return image;
        }

        private static void SavePillPreview(AppConfig cfg, CodexSnapshot snap, WidgetLayoutMode mode, string outPath)
        {
            cfg.SetLayoutMode(mode);
            System.Windows.Controls.Grid host = new System.Windows.Controls.Grid();
            WidgetWindow.PopulateContent(host, snap, cfg, Palette.Create(false));
            System.Windows.Controls.Border pill = new System.Windows.Controls.Border
            {
                CornerRadius = new CornerRadius(9),
                Background = Theme.FreezeBrush(Color.FromArgb(0xD8, 0x20, 0x22, 0x2A)),
                BorderBrush = Theme.FreezeBrush(Color.FromArgb(0x32, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Child = host,
                Height = mode == WidgetLayoutMode.Horizontal ? 38 : 40
            };
            System.Windows.Controls.Border bg = new System.Windows.Controls.Border
            {
                Background = Theme.FreezeBrush(Color.FromRgb(0x11, 0x13, 0x18)),
                Padding = new Thickness(18, 12, 18, 12),
                Child = pill
            };
            SaveElementPng(bg, 0, 0, outPath);
        }

        private static void SaveElementPng(FrameworkElement el, double width, double height, string path)
        {
            el.Measure(new Size(width > 0 ? width : double.PositiveInfinity, height > 0 ? height : double.PositiveInfinity));
            double w = Math.Ceiling(width > 0 ? width : el.DesiredSize.Width);
            double h = Math.Ceiling(height > 0 ? height : el.DesiredSize.Height);
            el.Arrange(new Rect(0, 0, w, h));
            el.UpdateLayout();

            RenderTargetBitmap rtb = new RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(el);
            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (FileStream fs = File.Create(path)) enc.Save(fs);
        }
    }

    public sealed class CodexTrayApp
    {
        private readonly Application _app;
        private readonly AppConfig _config;
        private readonly CodexMonitor _monitor;
        private readonly WidgetWindow _widget;
        private readonly PopupWindow _popup;
        private readonly uint _myPid;
        private readonly EventWaitHandle _exitSignal;
        private readonly DispatcherTimer _pollTimer;
        private readonly DispatcherTimer _posTimer;
        private readonly DispatcherTimer _delayedSyncTimer;
        private readonly DispatcherTimer _dismissTimer;
        private int _syncBurstStep;

        private CodexSnapshot _lastSnapshot = new CodexSnapshot();
        private bool _hiddenForFullscreen;
        private bool _widgetVisible;
        private bool _popupPositionedOnce;
        private bool _sending;
        private volatile bool _shuttingDown;
        private int _pollingFlag;
        private int _checkingUpdateFlag;
        private string _foundUpdateTag;
        private DateTime _lastUpdateCheckUtc = DateTime.MinValue;
        private DispatcherTimer _updateTimer;
        private string _codexExe;
        private IntPtr _fgHook;
        private IntPtr _minHook;
        private IntPtr _cloakHook;
        private IntPtr _tbShowHook;
        private IntPtr _tbLocHook;
        private uint _hookedTbTid;
        private Interop.WinEventDelegate _fgHookProc;
        private Interop.WinEventDelegate _tbHookProc;
        private IntPtr _lastTaskbarHwnd;
        private DateTime _popupOpenedUtc = DateTime.MinValue;
        private bool _folderPickerOpen;
        private IntPtr _popupOpenedFg = IntPtr.Zero;
        private bool _wasLeftDown;
        private bool _wasRightDown;
        private bool _wasMidDown;
        private bool _promptEditorWasOpen;
        private int _lastX = int.MinValue;
        private int _lastY = int.MinValue;
        private int _lastW = int.MinValue;
        private int _lastH = int.MinValue;
        private DateTime _lastPollUtc = DateTime.MinValue;
        private long? _observedResetEpoch;
        private long? _observedResetAtEpoch;
        private long _nextReceiptCheck;
        private bool _checkingReceipts;
        private bool _checkingRunningStops;
        private readonly Dictionary<string, long> _nextRunningStopCheck = new Dictionary<string, long>();
        private readonly Dictionary<string, KeyValuePair<string,int>> _runningStopAttempts = new Dictionary<string, KeyValuePair<string,int>>();
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> _transportRetryAfter = new System.Collections.Concurrent.ConcurrentDictionary<string, long>();

        public CodexTrayApp()
        {
            _config = AppConfig.Load();
            DiagnosticExport.Note("APP_START", "version=" + typeof(CodexTrayApp).Assembly.GetName().Version);
            Loc.SetLanguage(_config.Language);
            _myPid = (uint)Process.GetCurrentProcess().Id;

            bool isLight = Interop.IsSystemLightTheme();
            _app = new Application();
            _app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _monitor = new CodexMonitor();
            _monitor.SetHistoryCapacity(_config.HistorySize);

            _exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\CodexTray_ExitSignal_v1");

            _widget = new WidgetWindow(_config, isLight);
            _popup = new PopupWindow(_config, isLight);

            WireWidgetEvents(_widget);

            _popup.LayoutChanged += delegate { _widget.ApplyConfigChanges(); PositionWidget(true); PositionPopup(); };
            _popup.SizeChanged += delegate { if (_popup.IsVisible&&!_popup.IsRecipientHeightTransitionActive) PositionPopup(); };
            _popup.RecipientHeightTransitionCompleted += delegate { if(_popup.IsVisible)PositionPopup(); };
            _popup.SettingsChanged += delegate { _widget.ApplyConfigChanges(); PositionWidget(false); };
            _popup.RefreshThreadsRequested += delegate { DoPoll(true); };
            _popup.SelectCodexFolderRequested += ShowSelectCodexFolder;
            _popup.ContinueNowRequested += delegate { TriggerManualSend(); };
            _popup.SupportRequested += ShowSupport;
            _popup.UpdateRequested += TriggerSelfUpdate;
            _popup.ColorDialogRequested += ShowColorDialog;
            _popup.FallbackPortraitRequested += delegate { ClosePopup(); CustomPortrait.Choose(_widget); };
            _popup.ExitRequested += Shutdown;

            _popup.PreviewKeyDown += delegate(object s, System.Windows.Input.KeyEventArgs e)
            {
                if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; ClosePopup(); }
            };
            _popup.Activated += delegate
            {
                IntPtr h = new System.Windows.Interop.WindowInteropHelper(_popup).Handle;
                if (h != IntPtr.Zero) _popupOpenedFg = h;
            };
            _popup.Deactivated += delegate
            {
                // Grace period avoids Windows async foreground race closing popup immediately on open (TempTray v1.4.4 fix)
                // Also keep popup visible when user presses Win+Shift+S / Snipping Tool to screenshot it!
                IntPtr foreground = Interop.GetForegroundWindow();
                uint foregroundPid;
                Interop.GetWindowThreadProcessId(foreground, out foregroundPid);
                if (_popup.IsVisible && foreground != IntPtr.Zero && foregroundPid != _myPid &&
                    (DateTime.UtcNow - _popupOpenedUtc).TotalMilliseconds >= 180 && !Interop.IsScreenshotOverlay(foreground))
                    ClosePopup();
            };

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _pollTimer.Tick += delegate
            {
                if (_exitSignal.WaitOne(0)) { Shutdown(); return; }
                bool needFullPoll = (DateTime.UtcNow - _lastPollUtc).TotalMilliseconds >= _config.IntervalMs;
                if (needFullPoll) DoPoll(false);
                else if (_popup.IsVisible) _popup.UpdateSnapshot(_lastSnapshot);
            };

            _posTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            _posTimer.Tick += delegate { PositionWidget(false); };

            _delayedSyncTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            _delayedSyncTimer.Tick += delegate
            {
                PositionWidget(false);
                _syncBurstStep++;
                if (_syncBurstStep == 1) _delayedSyncTimer.Interval = TimeSpan.FromMilliseconds(70);
                else if (_syncBurstStep == 2) _delayedSyncTimer.Interval = TimeSpan.FromMilliseconds(110);
                else _delayedSyncTimer.Stop();
            };

            _dismissTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            _dismissTimer.Tick += CheckPopupDismiss;

            _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
            _updateTimer.Tick += delegate { CheckForUpdatesAsync(false); };
        }

        public int Run()
        {
            // Show immediately; quota verification may contact the local Codex service.
            _widget.UpdateSnapshot(_lastSnapshot);
            _widget.Show();
            PositionWidget(true);
            // Release one-time startup parsing buffers back to OS (keeps working set ~40-50 MB like TempTray)
            try { GC.Collect(2, GCCollectionMode.Optimized, true); Interop.TrimWorkingSet(); } catch { }

            _fgHookProc = OnWinEvent;
            uint hookFlags = Interop.WINEVENT_OUTOFCONTEXT | Interop.WINEVENT_SKIPOWNPROCESS;
            _fgHook = Interop.SetWinEventHook(
                Interop.EVENT_SYSTEM_FOREGROUND, Interop.EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, _fgHookProc, 0, 0, hookFlags);
            _minHook = Interop.SetWinEventHook(
                Interop.EVENT_SYSTEM_MINIMIZESTART, Interop.EVENT_SYSTEM_MINIMIZEEND,
                IntPtr.Zero, _fgHookProc, 0, 0, hookFlags);
            _cloakHook = Interop.SetWinEventHook(
                Interop.EVENT_OBJECT_CLOAKED, Interop.EVENT_OBJECT_UNCLOAKED,
                IntPtr.Zero, _fgHookProc, 0, 0, hookFlags);
            _tbHookProc = OnTaskbarWinEvent;
            EnsureTaskbarHooks();

            DoPoll(true);
            _pollTimer.Start();
            _posTimer.Start();
            _updateTimer.Start();

            ThreadPool.QueueUserWorkItem(delegate { _codexExe = CodexMonitor.FindBundledCodexExe(); });
            CheckForUpdatesAsync(true);

            _app.Run();
            return 0;
        }

        private void OnWinEvent(IntPtr hHook, uint ev, IntPtr hwnd, int obj, int child, uint tid, uint time)
        {
            if (_shuttingDown) return;
            bool isCloak = (ev == Interop.EVENT_OBJECT_CLOAKED || ev == Interop.EVENT_OBJECT_UNCLOAKED);
            if (isCloak && (obj != 0 || child != 0)) return;

            PositionWidget(false);
            // Only start a burst sync for foreground/minimize changes so unrelated cloak/uncloak events never stall show settle
            if (!isCloak)
            {
                _syncBurstStep = 0;
                _delayedSyncTimer.Stop();
                _delayedSyncTimer.Interval = TimeSpan.FromMilliseconds(40);
                _delayedSyncTimer.Start();

                if (_popup.IsVisible && (DateTime.UtcNow - _popupOpenedUtc).TotalMilliseconds >= 260)
                {
                    uint fgPid;
                    Interop.GetWindowThreadProcessId(hwnd, out fgPid);
                    if (fgPid != _myPid && !Interop.IsScreenshotOverlay(hwnd)) ClosePopup();
                }
            }
        }

        private void EnsureTaskbarHooks()
        {
            IntPtr tbHwnd = Interop.FindWindow("Shell_TrayWnd", null);
            if (tbHwnd == IntPtr.Zero) return;
            uint tbPid;
            uint tbTid = Interop.GetWindowThreadProcessId(tbHwnd, out tbPid);
            if (tbTid == 0 || tbTid == _hookedTbTid) return;

            try { if (_tbShowHook != IntPtr.Zero) { Interop.UnhookWinEvent(_tbShowHook); _tbShowHook = IntPtr.Zero; } } catch { }
            try { if (_tbLocHook != IntPtr.Zero) { Interop.UnhookWinEvent(_tbLocHook); _tbLocHook = IntPtr.Zero; } } catch { }

            uint flags = Interop.WINEVENT_OUTOFCONTEXT | Interop.WINEVENT_SKIPOWNPROCESS;
            _tbShowHook = Interop.SetWinEventHook(
                Interop.EVENT_OBJECT_SHOW, Interop.EVENT_OBJECT_REORDER,
                IntPtr.Zero, _tbHookProc, tbPid, tbTid, flags);
            _tbLocHook = Interop.SetWinEventHook(
                Interop.EVENT_OBJECT_LOCATIONCHANGE, Interop.EVENT_OBJECT_LOCATIONCHANGE,
                IntPtr.Zero, _tbHookProc, tbPid, tbTid, flags);
            _hookedTbTid = tbTid;
        }

        private void OnTaskbarWinEvent(IntPtr hHook, uint ev, IntPtr hwnd, int obj, int child, uint tid, uint time)
        {
            if (_shuttingDown || obj != 0 || child != 0) return;
            PositionWidget(false);
        }

        private void WireWidgetEvents(WidgetWindow w)
        {
            w.TogglePopupRequested += TogglePopup;
            w.PrepareContextMenu = delegate
            {
                if (_shuttingDown || _folderPickerOpen || _popup.IsPromptEditorOpen) return false;
                ClosePopup();
                return !_popup.IsVisible;
            };
            w.LayoutChanged += delegate { PositionWidget(true); };
            w.SettingsChanged += delegate { if (_popup.IsVisible) _popup.UpdateSnapshot(_lastSnapshot); PositionWidget(false); };
            w.LanguageChanged += OnLanguageChanged;
            w.SupportRequested += ShowSupport;
            w.ExportDiagnosticsRequested += ShowExportDiagnostics;
            w.SelectCodexFolderRequested += ShowSelectCodexFolder;
            w.ColorDialogRequested += ShowColorDialog;
            w.ContinueNowRequested += delegate { TriggerManualSend(); };
            w.TaskbarRecreated += delegate { _hookedTbTid = 0; EnsureTaskbarHooks(); PositionWidget(true); };
            w.DockAnchorUpdated += delegate { PositionWidget(false); };
            w.DisplayChanged += delegate { PositionWidget(true); };
            w.ThemeChanged += delegate { _popup.SetTheme(Interop.IsSystemLightTheme()); };
            w.ExitRequested += Shutdown;
        }

        private void OnLanguageChanged()
        {
            _widget.ApplyConfigChanges();
            _popup.RebuildForLanguage();
            PositionWidget(true);
            if (_popup.IsVisible) PositionPopup();
        }

        private void ShowExportDiagnostics()
        {
            if (_config.MemoryOnly || _shuttingDown || _folderPickerOpen || _popup.IsPromptEditorOpen) return;
            _folderPickerOpen = true;
            bool queued = false;
            try
            {
                _widget.CloseOpenMenu();
                ClosePopup();
                var dlg = new Microsoft.Win32.SaveFileDialog {
                    Title = Loc.T("Выгрузить диагностику CodexTray", "Export CodexTray diagnostics", "Вивантажити діагностику CodexTray"),
                    Filter = Loc.T("Текстовый журнал (*.txt)|*.txt", "Text log (*.txt)|*.txt", "Текстовий журнал (*.txt)|*.txt"),
                    DefaultExt = ".txt", AddExtension = true, OverwritePrompt = false,
                    FileName = "CodexTray-diagnostics-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt"
                };
                if (dlg.ShowDialog(_widget) != true) return;
                string snapshot = DiagnosticExport.Snapshot(_config, _lastSnapshot, _codexExe);
                string target = dlg.FileName;
                queued = ThreadPool.QueueUserWorkItem(delegate
                {
                    bool ok = false;
                    try { DiagnosticExport.WriteReport(target, snapshot); ok = true; } catch { }
                    if (!_shuttingDown) _widget.Dispatcher.BeginInvoke(new Action(delegate {
                        try {
                            if (_shuttingDown) return;
                            MessageBox.Show(_widget, ok
                            ? Loc.T("Журнал сохранён локально. Он никуда не отправляется автоматически. Проверьте его и при желании передайте разработчику. Никаких сообщений или токенов нет.",
                                    "Log saved locally. Nothing is sent automatically. Review it and share with the developer if you wish. It contains no messages or tokens.",
                                    "Журнал збережено локально. Нічого не надсилається автоматично. Перевірте його й за бажанням передайте розробнику. Звіт не містить повідомлень або токенів.") + "\n\n" + Loc.T("Если можете, приложите скрин CodexTray и ошибки, скрыв личные данные.", "If possible, attach a screenshot of CodexTray and the error, hiding private information.", "За можливості додайте знімок CodexTray і помилки, приховавши особисті дані.")
                            : Loc.T("Не удалось сохранить журнал. Выберите новое имя файла или другую папку.", "Could not save the log. Choose a new file name or a different folder.", "Не вдалося зберегти журнал. Виберіть нове ім’я файлу або іншу папку."),
                            "CodexTray", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
                        } catch { } finally { _folderPickerOpen = false; if (!_shuttingDown) PositionWidget(true); }
                    }));
                });
                if (!queued) throw new InvalidOperationException();
            }
            catch
            {
                if (!_shuttingDown) try { MessageBox.Show(_widget, Loc.T("Не удалось сохранить журнал. Выберите новое имя файла или другую папку.", "Could not save the log. Choose a new file name or a different folder.", "Не вдалося зберегти журнал. Виберіть нове ім’я файлу або іншу папку."), "CodexTray", MessageBoxButton.OK, MessageBoxImage.Warning); } catch { }
            }
            finally { if (!queued) { _folderPickerOpen = false; if (!_shuttingDown) PositionWidget(true); } }
        }

        private void ShowSupport()
        {
            ClosePopup();
            PopupWindow.ShowSupportDialog(Interop.IsSystemLightTheme());
        }

        internal sealed class FolderDialogOwner : System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }
            internal FolderDialogOwner(IntPtr handle) { Handle = handle; }
        }

        private void ShowSelectCodexFolder()
        {
            if (_shuttingDown || _folderPickerOpen || _popup.IsPromptEditorOpen) return;
            _folderPickerOpen = true;
            _widget.CloseOpenMenu();
            ClosePopup();
            // ContextMenu.Closed is asynchronous in WPF. Run the owned native
            // modal after the menu/overview has released capture and focus.
            _widget.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(RunFolderPicker));
        }

        private void RunFolderPicker()
        {
            FolderDialogOwner owner = null;
            bool saved = false;
            try
            {
                if (_shuttingDown) return;
                IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(_widget).Handle;
                if (hwnd == IntPtr.Zero || !Interop.IsWindow(hwnd)) throw new InvalidOperationException("Folder dialog owner unavailable.");
                owner = new FolderDialogOwner(hwnd);
                using (System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog())
                {
                    dlg.Description = Loc.T(
                        "Выберите папку данных Codex: .codex, sessions или home, где хранятся журналы чатов.",
                        "Select your Codex data folder: .codex, sessions, or home containing the chat logs.",
                        "Виберіть папку даних Codex: .codex, sessions або home з журналами чатів.");
                    dlg.ShowNewFolderButton = false;
                    string initial = _config.CodexHomePath;
                    if (string.IsNullOrWhiteSpace(initial) || !Directory.Exists(initial))
                        initial = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
                    if (Directory.Exists(initial)) dlg.SelectedPath = initial;
                    // The widget is a persistent HWND, unlike a closing WPF popup.
                    // Explicit ownership keeps the picker visible and modal even
                    // when the user has just switched left/right-click surfaces.
                    for (;;)
                    {
                        if (dlg.ShowDialog(owner) != System.Windows.Forms.DialogResult.OK) return;
                        string normalized;
                        if (!CodexMonitor.TryNormalizeSelectedCodexHome(dlg.SelectedPath,out normalized))
                        {
                            System.Windows.Forms.MessageBox.Show(owner,Loc.T(
                                "В этой папке нет данных Codex. Выберите папку .codex, содержащую sessions или archived_sessions, либо саму папку sessions.",
                                "No Codex data found in this folder. Choose .codex containing sessions or archived_sessions, or the sessions folder itself.",
                                "У цій папці немає даних Codex. Виберіть .codex із sessions або archived_sessions, або саму папку sessions."),
                                "CodexTray",System.Windows.Forms.MessageBoxButtons.OK,System.Windows.Forms.MessageBoxIcon.Warning);
                            continue;
                        }
                        string previous = _config.CodexHomePath;
                        _config.CodexHomePath = normalized;
                        if (!_config.TrySave())
                        {
                            _config.CodexHomePath = previous;
                            throw new IOException("Could not save folder setting.");
                        }
                        saved = true;
                        break;
                    }
                }
            }
            catch
            {
                string message = Loc.T("Не удалось открыть или сохранить выбор папки Codex. Предыдущая папка сохранена.",
                    "Could not open or save the Codex folder selection. Your previous folder is unchanged.",
                    "Не вдалося відкрити або зберегти вибір папки Codex. Попередню папку збережено.");
                if (owner != null && Interop.IsWindow(owner.Handle))
                    System.Windows.Forms.MessageBox.Show(owner,message,"CodexTray",System.Windows.Forms.MessageBoxButtons.OK,System.Windows.Forms.MessageBoxIcon.Warning);
                else SetLog(message);
            }
            finally
            {
                _folderPickerOpen = false;
                if (!_shuttingDown)
                {
                    PositionWidget(true);
                    if (saved) DoPoll(true);
                }
            }
        }

        private void ShowColorDialog()
        {
            ClosePopup();
            PopupWindow.ShowPillStyleDialog(_config, _lastSnapshot, Interop.IsSystemLightTheme(), delegate
            {
                _widget.ApplyConfigChanges();
            });
        }

        private void DoPoll(bool forceRescan)
        {
            // Run log scanning off the UI thread so the popup & taskbar never hitch!
            if (Interlocked.CompareExchange(ref _pollingFlag, 1, 0) != 0) return;
            _lastPollUtc = DateTime.UtcNow;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    CodexSnapshot snap = _monitor.Poll(_config, forceRescan);
                    if (_shuttingDown) return;
                    _widget.Dispatcher.BeginInvoke(new Action(delegate { ApplyPollSnapshot(snap); }));
                }
                catch { DiagnosticExport.Note("POLL_ERROR", "reason=PollException"); }
                finally { Interlocked.Exchange(ref _pollingFlag, 0); }
            });
        }

        internal static bool IsAutoRecipient(AppConfig cfg, ThreadInfo ti, CodexSnapshot snap)
        {
            if (cfg == null || ti == null || snap == null || !cfg.AutoEnabled ||
                cfg.SelectedThreadIds == null || !cfg.SelectedThreadIds.Contains(ti.Id) ||
                ti.InProgress || ti.State == ThreadStateKind.Working) return false;
            if (cfg.OnlyOnLimit && !ti.HitLimit && ti.State != ThreadStateKind.Limit5h && GetMatchingBudgetStop(cfg,ti) == null) return false;
            if (ti.State == ThreadStateKind.OldLimit) return false;
            if (ti.State == ThreadStateKind.Aborted && GetMatchingBudgetStop(cfg,ti) == null) return false;
            return true;
        }

        internal static bool ShouldCheckRunningStop(AppConfig cfg, ThreadInfo ti, CodexSnapshot snap, long now)
        {
            return cfg != null && ti != null && cfg.AutoEnabled && !cfg.AllowCredits &&
                cfg.SelectedThreadIds != null && cfg.SelectedThreadIds.Contains(ti.Id) &&
                ti.InProgress && ti.State == ThreadStateKind.Working && CodexMonitor.IsOrdinaryUsageBlocked(snap,now);
        }

        internal static BudgetStopRecord GetMatchingBudgetStop(AppConfig cfg, ThreadInfo ti)
        {
            BudgetStopRecord stopped;
            return cfg != null && ti != null && cfg.BudgetStops != null && cfg.BudgetStops.TryGetValue(ti.Id,out stopped) &&
                !string.IsNullOrEmpty(stopped.StartedTs) && !string.IsNullOrEmpty(stopped.UserTs) &&
                stopped.StartedTs == ti.LastStartedTs && stopped.UserTs == ti.LastUserMsgTs ? stopped : null;
        }

        internal static bool IsContinuousRecipient(AppConfig cfg, ThreadInfo ti)
        {
            if (cfg == null || ti == null || cfg.OnlyOnLimit || ti.HitLimit ||
                GetMatchingBudgetStop(cfg,ti) != null || ti.InProgress) return false;
            if (ti.State == ThreadStateKind.Idle)
                return string.IsNullOrEmpty(ti.LastStartedTs) && string.IsNullOrEmpty(ti.LastCompleteTs) &&
                    string.IsNullOrEmpty(ti.LastAbortedTs) && string.IsNullOrEmpty(ti.LastUserMsgTs);
            if (ti.State != ThreadStateKind.Completed || !string.IsNullOrEmpty(ti.ErrorMessage)) return false;
            DateTimeOffset ended, other;
            if (!DateTimeOffset.TryParse(ti.LastCompleteTs,out ended)) return false;
            if (!string.IsNullOrEmpty(ti.LastUserMsgTs) && (!DateTimeOffset.TryParse(ti.LastUserMsgTs,out other) || other > ended)) return false;
            if (!string.IsNullOrEmpty(ti.LastStartedTs) && (!DateTimeOffset.TryParse(ti.LastStartedTs,out other) || other > ended)) return false;
            if (!string.IsNullOrEmpty(ti.LastAbortedTs) && (!DateTimeOffset.TryParse(ti.LastAbortedTs,out other) || other >= ended)) return false;
            return true;
        }

        internal static bool SameAutoTurnSnapshot(ThreadInfo a, ThreadInfo b)
        {
            return a != null && b != null && !b.InProgress && a.Id == b.Id &&
                a.LastStartedTs == b.LastStartedTs && a.LastCompleteTs == b.LastCompleteTs &&
                a.LastAbortedTs == b.LastAbortedTs && a.LastUserMsgTs == b.LastUserMsgTs;
        }

        // Reset-only mode deduplicates windows; continuous mode deduplicates completed turns.
        internal static long? DueWindow(AppConfig cfg, ThreadInfo ti, CodexSnapshot snap, long now, long? observedResetEpoch, long? observedResetAtEpoch = null)
        {
            if (!IsAutoRecipient(cfg, ti, snap) || !CodexMonitor.CanDispatch(snap, cfg.AllowCredits, now)) return null;
            BudgetStopRecord stopped = GetMatchingBudgetStop(cfg,ti);
            if (stopped != null)
            {
                // Acknowledged stops must actually end as an interruption, never restart an unrelated completion.
                if (ti.State != ThreadStateKind.Aborted || stopped.ResetEpoch <= 0 || !CodexMonitor.CanDispatch(snap,false,now)) return null;
                long readyAt = observedResetEpoch.HasValue && observedResetAtEpoch.HasValue &&
                    Math.Abs((double)observedResetEpoch.Value - stopped.ResetEpoch) <= 600 ? observedResetAtEpoch.Value : stopped.ResetEpoch;
                if (now < readyAt + cfg.BufferSec || now - readyAt > 6 * 3600) return null;
                return stopped.ResetEpoch;
            }
            if (IsContinuousRecipient(cfg,ti))
            {
                if (ti.State == ThreadStateKind.Idle) return 1L; // single verified empty-history opportunity
                DateTimeOffset completed;
                if (!DateTimeOffset.TryParse(ti.LastCompleteTs,out completed)) return null;
                long epoch = completed.ToUnixTimeSeconds();
                return epoch > 0 && epoch <= now ? (long?)epoch : null;
            }
            // Do not infer completion of an unknown idle or explicitly aborted turn.
            if (!ti.HitLimit && ti.State != ThreadStateKind.Limit5h) return null;
            bool paid = cfg.AllowCredits && ti.HitLimit && CodexMonitor.CanUseCreditsNow(snap, now);
            if (paid)
            {
                return ti.RetryEpoch ?? snap.Reset5hEpoch ?? snap.ResetWeeklyEpoch;
            }
            if (snap.WeeklyBlocked) return null;
            // A live window change can occur before a previously announced retry clock. Use its
            // stable old-window identity for dedupe, and its actual observed time for the buffer.
            bool useObserved = observedResetEpoch.HasValue && (!ti.RetryEpoch.HasValue ||
                Math.Abs((double)ti.RetryEpoch.Value - observedResetEpoch.Value) <= 600);
            if (!useObserved && observedResetEpoch.HasValue && observedResetAtEpoch.HasValue && ti.HitLimit)
            {
                DateTimeOffset ended;
                useObserved = DateTimeOffset.TryParse(ti.LastCompleteTs,out ended) && ended.ToUnixTimeSeconds() <= observedResetAtEpoch.Value;
            }
            if (ti.State == ThreadStateKind.LongLimit && !useObserved) return null;
            // A new account window is not the reset this stopped thread was waiting for.
            // With limit-only auto continuation, require its historical retry identity
            // or an actual observed live reset before scheduling a new submission.
            if (ti.HitLimit && !useObserved && !ti.RetryEpoch.HasValue) return null;
            long? eff = useObserved ? observedResetEpoch : ti.RetryEpoch ?? CodexMonitor.ComputeEffectiveReset(ti, snap);
            long? ready = useObserved ? observedResetAtEpoch ?? observedResetEpoch : eff;
            if (!eff.HasValue || !ready.HasValue || now < ready.Value + cfg.BufferSec) return null;
            // Do not dispatch for an ancient window when opening the tray after an extended absence.
            if (now - ready.Value > 6 * 3600) return null;
            return eff;
        }

        internal static bool AlreadyAttempted(SentRecord record, long window, ThreadInfo thread = null, bool continuous = false)
        {
            if (record == null) return false;
            if (record.HasPending) return true;
            if (continuous && thread != null)
                return string.Equals(record.CompleteTs ?? "",thread.LastCompleteTs ?? "",StringComparison.Ordinal);
            return (
                (record.ResetEpoch > 0 && Math.Abs((double)record.ResetEpoch - window) <= 600) ||
                (thread != null && thread.HitLimit && !string.IsNullOrWhiteSpace(thread.LastCompleteTs) &&
                 string.Equals(record.CompleteTs, thread.LastCompleteTs, StringComparison.Ordinal)));
        }

        internal static long ReservationResetEpoch(AppConfig cfg, ThreadInfo ti, long? window, SentRecord old)
        {
            // A completed-turn timestamp is not an account reset identity.
            return IsContinuousRecipient(cfg,ti) ? 0L : window ?? (old != null ? old.ResetEpoch : 0L);
        }

        internal static bool MaySubmitReserved(AppConfig cfg, string id, bool automatic, CodexSnapshot snap, long now,
                                               SentRecord expected = null)
        {
            if (cfg == null || cfg.SelectedThreadIds == null || !cfg.SelectedThreadIds.Contains(id) ||
                (automatic && !cfg.AutoEnabled) || !CodexMonitor.CanDispatch(snap, cfg.AllowCredits, now)) return false;
            if (expected == null) return true;
            SentRecord current;
            return cfg.SentHistory != null && cfg.SentHistory.TryGetValue(id, out current) && ReferenceEquals(current, expected) &&
                (expected.PendingExistingDraft || (expected.PendingPerChat == cfg.UsePerChatMessages &&
                string.Equals(expected.PendingText, cfg.GetMessageForThread(id), StringComparison.Ordinal)));
        }

        internal static bool RestoreUnsubmittedReservation(AppConfig cfg, string id, SentRecord expected, SentRecord previous)
        {
            SentRecord current;
            if (cfg == null || cfg.SentHistory == null || expected == null ||
                !cfg.SentHistory.TryGetValue(id, out current) || !ReferenceEquals(current, expected)) return false;
            if (previous == null) cfg.SentHistory.Remove(id);
            else cfg.SentHistory[id] = previous;
            if (cfg.TrySave()) return true;
            // If disk still contains the reservation, retain it in memory too: never lose our duplicate safeguard.
            cfg.SentHistory[id] = expected;
            return false;
        }

        private SentRecord Previous(string id)
        {
            SentRecord found;
            return _config.SentHistory != null && _config.SentHistory.TryGetValue(id, out found) ? found : null;
        }

        private static string CreditPauseText()
        {
            return Loc.T("Пауза: доступная квота или разрешённые кредиты не подтверждены.",
                         "Paused: included quota or permitted credits could not be verified.",
                         "Пауза: доступну квоту або дозволені кредити не підтверджено.");
        }

        internal static int PruneConfirmedMissingSelections(AppConfig cfg, CodexSnapshot snap)
        {
            if (cfg == null || snap == null || cfg.SelectedThreadIds == null || snap.ConfirmedMissingSelections == null ||
                snap.ConfirmedMissingSelections.Count == 0 || snap.SelectionScanHome == null ||
                !string.Equals((cfg.CodexHomePath ?? "").Trim(), snap.SelectionScanHome, StringComparison.OrdinalIgnoreCase)) return 0;
            var absent = new HashSet<string>(snap.ConfirmedMissingSelections, StringComparer.OrdinalIgnoreCase);
            // A visible live row always supersedes the negative evidence. Preserve drafts and
            // receipt history, and change only selection, not the actual Codex chat or its data.
            foreach (ThreadInfo ti in snap.Threads) if (ti != null) absent.Remove(ti.Id);
            List<string> previous = cfg.SelectedThreadIds;
            List<string> next = previous.FindAll(delegate(string id) { return !absent.Contains(id); });
            int removed = previous.Count - next.Count;
            if (removed == 0) return 0;
            cfg.SelectedThreadIds = next;
            if (!cfg.TrySave()) { cfg.SelectedThreadIds = previous; return 0; }
            return removed;
        }

        private void ApplyPollSnapshot(CodexSnapshot snap)
        {
            long now = CodexMonitor.NowEpoch();
            if (!_sending && !_folderPickerOpen && !_popup.IsPromptEditorOpen)
            {
                int removed = PruneConfirmedMissingSelections(_config, snap);
                if (removed > 0) DiagnosticExport.Note("SELECTION_PRUNED", "count=" + removed);
            }
            _observedResetEpoch = snap.ObservedResetWindowEpoch;
            _observedResetAtEpoch = snap.ObservedResetAtEpoch;
            _lastSnapshot = snap;
            _widget.UpdateSnapshot(snap);
            if (_popup.IsVisible) _popup.UpdateSnapshot(snap);
            CheckRunningBudgetStops(snap, now);
            if (_sending) { DiagnosticExport.Note("POLL_GATE", "gate=BatchInProgress"); return; }

            CheckDelayedReceipts(snap, now);
            string pollGate = _folderPickerOpen ? "DialogOpen" : _popup.IsPromptEditorOpen ? "PromptEditorOpen" :
                !_config.AutoEnabled ? "AutoDisabled" : !CodexMonitor.CanDispatch(snap, _config.AllowCredits, now) ? "QuotaNotAuthorized" : "EvaluateTargets";
            DiagnosticExport.Note("POLL_GATE", "gate=" + pollGate + " selected=" + (_config.SelectedThreadIds == null ? 0 : _config.SelectedThreadIds.Count) +
                " quota=" + DiagnosticExport.QuotaGate(snap,_config.AllowCredits,now));
            if (pollGate != "EvaluateTargets") return;
            List<ThreadInfo> ready = new List<ThreadInfo>();
            foreach (ThreadInfo ti in snap.Threads)
            {
                long? window = DueWindow(_config, ti, snap, now, _observedResetEpoch, _observedResetAtEpoch);
                long retryAfter;
                bool backingOff = _transportRetryAfter.TryGetValue(ti.Id, out retryAfter) && now < retryAfter;
                bool attempted = window.HasValue && AlreadyAttempted(Previous(ti.Id), window.Value, ti, IsContinuousRecipient(_config,ti));
                if (_config.SelectedThreadIds != null && _config.SelectedThreadIds.Contains(ti.Id))
                {
                    string reason = backingOff ? "TransportBackoff" : ti.InProgress || ti.State == ThreadStateKind.Working ? "Working" :
                        !IsAutoRecipient(_config,ti,snap) ? "RecipientNotEligible" : !window.HasValue ? "WindowNotDue" :
                        attempted ? "AlreadyAttemptedOrPending" : "Ready";
                    DiagnosticExport.Note("TARGET_GATE", "target=" + DiagnosticExport.TargetTag(ti.Id) + " state=" + ti.State +
                        " limit=" + ti.HitLimit + " retry=" + (ti.RetryEpoch.HasValue ? ti.RetryEpoch.Value.ToString(CultureInfo.InvariantCulture) : "unknown") + " gate=" + reason);
                }
                if (backingOff) continue;
                if (window.HasValue && !attempted) ready.Add(ti);
            }
            if (ready.Count > 0) TriggerBatchSend(ready, true);
        }

        private void CheckRunningBudgetStops(CodexSnapshot snap, long now)
        {
            if (_checkingRunningStops || !_config.AutoEnabled || _config.AllowCredits || !CodexMonitor.IsOrdinaryUsageBlocked(snap,now)) return;
            var targets = new List<ThreadInfo>();
            foreach (ThreadInfo ti in snap.Threads)
            {
                long retry;
                if (ShouldCheckRunningStop(_config,ti,snap,now) && GetMatchingBudgetStop(_config,ti) == null &&
                    (!_nextRunningStopCheck.TryGetValue(ti.Id,out retry) || now >= retry)) targets.Add(ti);
            }
            if (targets.Count == 0) return;
            _checkingRunningStops = true;
            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    foreach (ThreadInfo ti in targets)
                    {
                        if (_shuttingDown) break;
                        string submittedTurn = null;
                        RunningStopResult result = CodexMonitor.TryInterruptRunningThread(ti, delegate(string turn, CodexSnapshot spend, Action write)
                        {
                            bool requested = false;
                            if (_shuttingDown) return false;
                            ThreadInfo latest = _monitor.RefreshSingleThread(ti);
                            if (latest == null || !latest.InProgress || latest.LastStartedTs != ti.LastStartedTs || latest.LastUserMsgTs != ti.LastUserMsgTs) return false;
                            _widget.Dispatcher.Invoke(new Action(delegate {
                                if (_shuttingDown || !ShouldCheckRunningStop(_config,ti,spend,CodexMonitor.NowEpoch())) return;
                                BudgetStopRecord known;
                                if (_config.BudgetStops.TryGetValue(ti.Id,out known) && known.TurnId == turn) return;
                                KeyValuePair<string,int> attempt;
                                int count = _runningStopAttempts.TryGetValue(ti.Id,out attempt) && attempt.Key == turn ? attempt.Value : 0;
                                if (count >= 3) return;
                                _runningStopAttempts[ti.Id] = new KeyValuePair<string,int>(turn,count+1);
                                submittedTurn = turn;
                                write();
                                requested = true;
                            }));
                            return requested;
                        });
                        if (_shuttingDown) break;
                        _widget.Dispatcher.Invoke(new Action(delegate {
                            _nextRunningStopCheck[ti.Id] = CodexMonitor.NowEpoch() + (result == RunningStopResult.Unconfirmed ? 30 : 15);
                            if (result == RunningStopResult.Requested && submittedTurn != null)
                            {
                                long reset = (snap.WeeklyBlocked ? snap.ResetWeeklyEpoch : snap.Reset5hEpoch) ?? 0;
                                _config.BudgetStops[ti.Id] = new BudgetStopRecord { TurnId=submittedTurn, StartedTs=ti.LastStartedTs, UserTs=ti.LastUserMsgTs, ResetEpoch=reset };
                                _config.TrySave();
                                SetLog(Loc.T("Запрошена остановка из-за лимита: ","Quota stop requested: ","Запитано зупинку через ліміт: ") + Short(ti.Title));
                            }
                            else if (result == RunningStopResult.Unconfirmed)
                                SetLog(Loc.T("Лимит: остановка не подтверждена: ","Quota stop could not be confirmed: ","Ліміт: зупинку не підтверджено: ") + Short(ti.Title));
                        }));
                    }
                }
                finally
                {
                    if (!_shuttingDown) _widget.Dispatcher.BeginInvoke(new Action(delegate { _checkingRunningStops = false; }));
                }
            });
        }

        private void TriggerManualSend()
        {
            if (_sending || _popup.IsPromptEditorOpen) { DiagnosticExport.Note("MANUAL_GATE", "gate=BusyOrEditing"); return; }
            List<ThreadInfo> targets = new List<ThreadInfo>();
            if (_config.SelectedThreadIds != null)
                foreach (ThreadInfo ti in _lastSnapshot.Threads)
                    if (_config.SelectedThreadIds.Contains(ti.Id) && !ti.InProgress) targets.Add(ti);
            if (targets.Count == 0)
            {
                DiagnosticExport.Note("MANUAL_GATE", "gate=NoIdleSelectedTarget");
                _popup.SetLogLine(Loc.T("Выбери хотя бы один неработающий чат.", "Select at least one chat that is not running.",
                                        "Вибери хоча б один чат, у якому зараз не виконується завдання."));
                return;
            }
            DiagnosticExport.Note("MANUAL_GATE", "gate=Requested count=" + targets.Count);
            TriggerBatchSend(targets, false);
        }

        internal static bool HasReceipt(ThreadInfo ti, SentRecord rec)
        {
            return rec != null && rec.HasPending && (rec.PendingExistingDraft
                ? DraftTransport.HasNewDraftReceipt(ti, rec.PendingOffset)
                : CodexMonitor.HasNewUserMessage(ti, rec.PendingOffset, rec.PendingText));
        }

        private void ConfirmReceipt(ThreadInfo ti, SentRecord rec)
        {
            if (!ReferenceEquals(rec, Previous(ti.Id)) || !rec.HasPending) return;
            if (!rec.PendingExistingDraft) _config.MarkMessageConfirmed(ti.Id, rec.PendingText, rec.PendingPerChat ?? _config.UsePerChatMessages);
            rec.PendingExistingDraft = false;
            rec.PendingText = null;
            rec.PendingOffset = 0;
            rec.PendingPerChat = null;
            bool saved = _config.TrySave();
            DiagnosticExport.Note("RECEIPT", "target=" + DiagnosticExport.TargetTag(ti.Id) + " saved=" + saved);
            if (_popup.IsVisible) _popup.UpdateSnapshot(_lastSnapshot);
            SetLog((saved
                ? Loc.T("✔ Доставка подтверждена: ", "✔ Delivery confirmed: ", "✔ Доставку підтверджено: ")
                : Loc.T("Доставлено, но не удалось сохранить настройки: ", "Delivered, but settings could not be saved: ",
                        "Доставлено, але не вдалося зберегти налаштування: ")) + Short(ti.Title));
        }

        private void CheckDelayedReceipts(CodexSnapshot snap, long now)
        {
            if (_checkingReceipts || now < _nextReceiptCheck) return;
            _nextReceiptCheck = now + 10;
            var jobs = new List<KeyValuePair<ThreadInfo, SentRecord>>();
            foreach (ThreadInfo ti in snap.Threads)
            {
                SentRecord rec = Previous(ti.Id);
                if (rec != null && rec.HasPending)
                    jobs.Add(new KeyValuePair<ThreadInfo, SentRecord>(ti, rec));
            }
            if (jobs.Count == 0) return;
            _checkingReceipts = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    foreach (var job in jobs)
                    {
                        if (_shuttingDown) break;
                        ThreadInfo ti = job.Key;
                        SentRecord rec = job.Value;
                        if (HasReceipt(ti, rec))
                            _widget.Dispatcher.BeginInvoke(new Action(delegate { ConfirmReceipt(ti, rec); }));
                    }
                }
                finally
                {
                    if (!_shuttingDown) _widget.Dispatcher.BeginInvoke(new Action(delegate { _checkingReceipts = false; }));
                }
            });
        }

        private static long GetReceiptOffset(ThreadInfo ti)
        {
            try { return new FileInfo(ti.FilePath).Length; } catch { return -1; }
        }

        // Reserve on disk BEFORE invoking the transport. If the process crashes or Codex
        // acknowledges late, never blindly resend. One failed chat cannot consume another's text.
        private void TriggerBatchSend(List<ThreadInfo> targets, bool automatic)
        {
            if (_sending || targets.Count == 0) return;
            _sending = true;
            _popup.SetSendingState(true);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    foreach (ThreadInfo listed in targets)
                    {
                        if (_shuttingDown) break;
                        try { DispatchOne(listed, automatic); }
                        catch { DiagnosticExport.Note("DISPATCH_RESULT", "target=" + DiagnosticExport.TargetTag(listed.Id) + " result=Exception"); SetLog(Loc.T("Не удалось проверить отправку: ", "Could not verify send: ",
                                             "Не вдалося перевірити надсилання: ") + Short(listed.Title)); }
                        finally
                        {
                            // Bound retries even when the global poll allows sending but this thread's
                            // permission, receipt log, reservation or transport preflight is unavailable.
                            // Explicit manual sends still bypass this automatic backoff.
                            _transportRetryAfter[listed.Id] = CodexMonitor.NowEpoch() + 15;
                        }
                    }
                }
                finally
                {
                    if (!_shuttingDown) _widget.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _sending = false;
                        _popup.SetSendingState(false);
                        DoPoll(true);
                    }));
                }
            });
        }

        private void DispatchOne(ThreadInfo ti, bool automatic)
        {
            using(var timing=new DispatchTiming())
            {
                timing.DiagnosticTarget = DiagnosticExport.TargetTag(ti.Id);
                DiagnosticExport.Note("DISPATCH_START", "target=" + timing.DiagnosticTarget + " automatic=" + automatic);
                DispatchOne(ti,automatic,timing);
            }
        }

        private void DispatchOne(ThreadInfo ti,bool automatic,DispatchTiming timing)
        {
            // Poll after the previous target finished; credit availability and window state can change mid-batch.
            CodexSnapshot fresh = _monitor.Poll(_config, false);
            timing.Mark(DispatchPhase.Poll);
            ThreadInfo candidate = fresh.Threads.Find(delegate(ThreadInfo t) { return t.Id == ti.Id; });
            if (candidate == null) { timing.Outcome="TargetNotFound"; return; }
            if (!CodexMonitor.RefreshSpendPermission(fresh, candidate)) { timing.Outcome="InitialQuotaUnavailable"; SetLog(CreditPauseText()); return; }
            timing.Mark(DispatchPhase.InitialQuota);
            bool eligible = false;
            _widget.Dispatcher.Invoke(new Action(delegate
            {
                long now = CodexMonitor.NowEpoch();
                if (_shuttingDown || _folderPickerOpen || _popup.IsPromptEditorOpen || !MaySubmitReserved(_config, candidate.Id, automatic, fresh, now)) return;
                long? window = DueWindow(_config, candidate, fresh, now, _observedResetEpoch, _observedResetAtEpoch);
                SentRecord old = Previous(candidate.Id);
                if (HasReceipt(candidate, old)) { ConfirmReceipt(candidate, old); return; }
                if (automatic && (!window.HasValue || AlreadyAttempted(old, window.Value, candidate, IsContinuousRecipient(_config,candidate)))) return;
                if (old != null && old.HasPending)
                {
                    if (automatic || MessageBox.Show(_popup,
                        Loc.T("Предыдущая отправка в этот чат не подтверждена. Повтор может создать дубль. Отправить ещё раз?",
                              "The last send to this chat was not confirmed. Retrying may create a duplicate. Send again?",
                              "Попереднє надсилання в цей чат не підтверджено. Повтор може створити дублікат. Надіслати ще раз?"),
                        Short(candidate.Title), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                }
                eligible = true;
            }));
            if (!eligible) { timing.Outcome="InitialEligibilityDenied"; return; }
            timing.Mark(DispatchPhase.Eligible);
            SetLog(Loc.T("Проверяем выбранный чат…","Checking selected chat…","Перевіряємо вибраний чат…"));
            using (DraftTarget draft = DraftTransport.Probe(candidate, SetLog, !automatic, fresh.KnownCodexHomes,timing))
            {
                timing.Mark(DispatchPhase.DraftProbeDone);
                DiagnosticExport.Note("DRAFT_PROBE", "target=" + timing.DiagnosticTarget + " state=" + draft.State + " reason=" + (draft.DiagnosticReason ?? "Unknown") + " waiting=" + draft.WaitingForComposer);
                if (draft.State == DraftState.Unknown)
                {
                    timing.Outcome="DraftNotVerified";
                    SetLog(Loc.T("Пауза: ", "Paused: ", "Пауза: ") +
                        (string.IsNullOrEmpty(draft.FailureReason) ? Loc.T("Проверка чата не завершена","Chat verification incomplete","Перевірку чату не завершено") : draft.FailureReason) +
                        " · " + Short(candidate.Title));
                    return;
                }
                DispatchVerifiedDraft(candidate, automatic, fresh, draft,timing);
            }
        }

        private void DispatchVerifiedDraft(ThreadInfo candidate, bool automatic, CodexSnapshot fresh, DraftTarget draft,DispatchTiming timing)
        {
            bool existing = draft.State == DraftState.Occupied;
            CodexMonitor.DaemonReadyToken ready=null;
            if (!existing)
            {
                // Preparing a local dependency does not send anything. Do not reconnect to
                // the quota API repeatedly within the same 15-second preparation window.
                // A fresh quota request remains mandatory immediately before actual sending.
                Func<bool> setupPreflight=delegate
                {
                    if(_shuttingDown)return false;
                    if(DispatchTiming.SetupQuotaNeedsRefresh(fresh,CodexMonitor.NowEpoch()))
                    {
                        if(!CodexMonitor.RefreshSpendPermission(fresh,candidate))return false;
                        timing.Mark(DispatchPhase.SetupQuota);
                    }
                    ThreadInfo latest=_monitor.RefreshSingleThread(candidate);
                    return latest!=null&&!latest.InProgress&&SameAutoTurnSnapshot(candidate,latest);
                };
                Func<bool> mayProvision=delegate
                {
                    if(!setupPreflight())return false;
                    bool allowed=false;
                    _widget.Dispatcher.Invoke(new Action(delegate
                    {
                        allowed=!_shuttingDown&&!_folderPickerOpen&&!_popup.IsPromptEditorOpen &&
                            MaySubmitReserved(_config,candidate.Id,automatic,fresh,CodexMonitor.NowEpoch()) &&
                            (!automatic || IsAutoRecipient(_config,candidate,fresh)) &&
                            DraftTransport.Verify(draft,DraftState.Empty);
                    }));
                    return allowed;
                };
                SetLog(Loc.T("Проверяем локальную службу…","Checking local service…","Перевіряємо локальну службу…"));
                ready=CodexMonitor.EnsureQueueReady(candidate,delegate(ProcessStartInfo psi)
                {
                    if (!setupPreflight()) return null;
                    Process started=null;
                    _widget.Dispatcher.Invoke(new Action(delegate
                    {
                        if (_shuttingDown || _folderPickerOpen || _popup.IsPromptEditorOpen ||
                            !MaySubmitReserved(_config,candidate.Id,automatic,fresh,CodexMonitor.NowEpoch()) ||
                            (automatic && !IsAutoRecipient(_config,candidate,fresh)) ||
                            !DraftTransport.Verify(draft,DraftState.Empty)) return;
                        started=Process.Start(psi);
                    }));
                    return started;
                },mayProvision,SetLog,timing);
                if (ready==null)
                {
                    timing.Outcome="DaemonUnavailable";
                    DiagnosticExport.Note("DAEMON_RESULT","target=" + timing.DiagnosticTarget + " result=Unavailable");
                    SetLog(Loc.T("Локальная служба Codex недоступна [Q01/Q03]","Local Codex daemon unavailable [Q01/Q03]","Локальна служба Codex недоступна [Q01/Q03]"));
                    return;
                }
            }
            if(!existing) { timing.Mark(DispatchPhase.DaemonReady); DiagnosticExport.Note("DAEMON_RESULT","target=" + timing.DiagnosticTarget + " result=Ready"); }
            // The initial quota read is checked again immediately before the actual queue or
            // native Send. Avoid an unnecessary third app-server connection after opening.
            ThreadInfo before = _monitor.RefreshSingleThread(candidate);
            if (before == null || before.InProgress || _shuttingDown) { timing.Outcome="TargetChangedOrUnavailable"; return; }
            if (automatic && !SameAutoTurnSnapshot(candidate,before)) { timing.Outcome="TurnChanged"; return; }
            long offset = GetReceiptOffset(candidate);
            if (offset < 0) { timing.Outcome="ReceiptLogUnavailable"; SetLog(Loc.T("Нет журнала для проверки доставки: ", "Cannot verify receipt; no log: ",
                                            "Немає журналу для перевірки доставки: ") + Short(candidate.Title)); return; }
            SentRecord reservation = null;
            SentRecord previousReservation = null;
            string msg = null;
            _widget.Dispatcher.Invoke(new Action(delegate
            {
                long now = CodexMonitor.NowEpoch();
                if (_shuttingDown || _config.SelectedThreadIds == null || !_config.SelectedThreadIds.Contains(candidate.Id) ||
                    (automatic && !_config.AutoEnabled)) return;
                if (!CodexMonitor.CanDispatch(fresh, _config.AllowCredits, now))
                {
                    SetLog(CreditPauseText());
                    return;
                }
                long? window = DueWindow(_config, candidate, fresh, now, _observedResetEpoch, _observedResetAtEpoch);
                SentRecord old = Previous(candidate.Id);
                if (automatic && (!window.HasValue || AlreadyAttempted(old, window.Value, candidate, IsContinuousRecipient(_config,candidate)))) return;
                if (old != null && old.HasPending)
                {
                    if (HasReceipt(candidate, old))
                    {
                        ConfirmReceipt(candidate, old);
                        return;
                    }
                    if (automatic) return;
                }
                // The retry dialog is modal and may have remained open while Codex accepted the old message.
                if (HasReceipt(candidate, old))
                {
                    ConfirmReceipt(candidate, old);
                    return;
                }
                if (_shuttingDown || _folderPickerOpen || _popup.IsPromptEditorOpen || !MaySubmitReserved(_config, candidate.Id, automatic, fresh, CodexMonitor.NowEpoch()))
                {
                    SetLog(CreditPauseText());
                    return;
                }
                offset = GetReceiptOffset(candidate);
                if (offset < 0) return;
                msg = existing ? null : _config.GetMessageForThread(candidate.Id);
                if (!existing && string.IsNullOrWhiteSpace(msg)) return;
                if (!existing && !CodexMonitor.IsQueueMessageLengthValid(candidate, msg))
                {
                    timing.Outcome="MessageTooLong";
                    SetLog(Loc.T("Сообщение слишком длинное для команды Codex. Сократите текст или разбейте его на части; черновик сохранён.",
                                 "Message is too long for the Codex command. Shorten it or split it into parts; your draft is kept.",
                                 "Повідомлення задовге для команди Codex. Скоротіть текст або поділіть на частини; чернетку збережено."));
                    return;
                }
                SentRecord rec = new SentRecord { ResetEpoch = ReservationResetEpoch(_config,candidate,window,old),
                    CompleteTs = before.LastCompleteTs, PendingText = msg, PendingExistingDraft = existing, PendingOffset = offset, PendingPerChat = _config.UsePerChatMessages };
                if (_config.SentHistory == null) _config.SentHistory = new Dictionary<string, SentRecord>();
                _config.SentHistory[candidate.Id] = rec;
                if (!_config.TrySave())
                {
                    timing.Outcome="ReservationSaveFailed";
                    if (old == null) _config.SentHistory.Remove(candidate.Id);
                    else _config.SentHistory[candidate.Id] = old;
                    SetLog(Loc.T("Отправка отменена: не удалось сохранить очередь.", "Send cancelled: could not save the queue.",
                                 "Надсилання скасовано: не вдалося зберегти чергу."));
                    return;
                }
                reservation = rec;
                previousReservation = old;
            }));
            if (reservation == null) { if(timing.Outcome=="Incomplete") timing.Outcome="ReservationDenied"; return; }
            timing.Mark(DispatchPhase.Reserved);
            SetLog(Loc.T("Проверяем квоту перед отправкой…","Checking quota before sending…","Перевіряємо квоту перед надсиланням…"));
            // The transport performs its readiness probe before invoking this callback. Serialize
            // the final authorization and actual Process.Start on the settings/UI thread: no UI
            // edit can revoke permission or change the draft in between these two operations.
            Func<ProcessStartInfo, Process> startAuthorized = delegate(ProcessStartInfo psi)
            {
                if (_shuttingDown || !CodexMonitor.RefreshSpendPermission(fresh,candidate)) return null;
                timing.Mark(DispatchPhase.FinalQuota);
                ThreadInfo latest = _monitor.RefreshSingleThread(candidate);
                if (latest == null || latest.InProgress || latest.LastUserMsgTs != before.LastUserMsgTs ||
                    (automatic && !SameAutoTurnSnapshot(before,latest))) return null;
                Process started = null;
                _widget.Dispatcher.Invoke(new Action(delegate
                {
                    if (_shuttingDown || _folderPickerOpen || _popup.IsPromptEditorOpen || !MaySubmitReserved(_config, candidate.Id, automatic, fresh, CodexMonitor.NowEpoch(), reservation)) return;
                    // Set the receipt boundary after the readiness probe so unrelated earlier
                    // log events cannot confirm this new queue invocation.
                    long latestOffset = GetReceiptOffset(candidate);
                    if (latestOffset < 0 || latestOffset < offset) return;
                    if (latestOffset != offset)
                    {
                        long original = reservation.PendingOffset;
                        reservation.PendingOffset = latestOffset;
                        if (!_config.TrySave()) { reservation.PendingOffset = original; return; }
                        offset = latestOffset;
                    }
                    if (_shuttingDown || _folderPickerOpen || _popup.IsPromptEditorOpen || !MaySubmitReserved(_config, candidate.Id, automatic, fresh, CodexMonitor.NowEpoch(), reservation) ||
                        (automatic && !IsAutoRecipient(_config,candidate,fresh))) return;
                    if (!DraftTransport.Verify(draft, DraftState.Empty)) return;
                    timing.Mark(DispatchPhase.FinalDraft);
                    started = Process.Start(psi);
                    timing.Mark(DispatchPhase.QueueLaunch);
                    if (started == null) throw new InvalidOperationException("Queue launch returned no process.");
                }));
                return started;
            };
            Func<Action, bool> invokeAuthorized = delegate(Action invoke)
            {
                if (_shuttingDown || !CodexMonitor.RefreshSpendPermission(fresh, candidate)) return false;
                timing.Mark(DispatchPhase.FinalQuota);
                ThreadInfo latest = _monitor.RefreshSingleThread(candidate);
                if (latest == null || latest.InProgress || latest.LastUserMsgTs != before.LastUserMsgTs ||
                    (automatic && !SameAutoTurnSnapshot(before,latest))) return false;
                bool authorized = false;
                _widget.Dispatcher.Invoke(new Action(delegate
                {
                    if (_shuttingDown || _folderPickerOpen || _popup.IsPromptEditorOpen || !MaySubmitReserved(_config, candidate.Id, automatic, fresh, CodexMonitor.NowEpoch(), reservation)) return;
                    long latestOffset = GetReceiptOffset(candidate);
                    if (latestOffset < offset || latestOffset < 0) return;
                    if (latestOffset != offset)
                    {
                        long original = reservation.PendingOffset;
                        reservation.PendingOffset = latestOffset;
                        if (!_config.TrySave()) { reservation.PendingOffset = original; return; }
                        offset = latestOffset;
                    }
                    if (!MaySubmitReserved(_config, candidate.Id, automatic, fresh, CodexMonitor.NowEpoch(), reservation) ||
                        (automatic && !IsAutoRecipient(_config,candidate,fresh))) return;
                    authorized = true;
                    invoke();
                }));
                return authorized;
            };
            QueueSubmission result = existing ? DraftTransport.TryInvoke(draft, invokeAuthorized, SetLog,timing)
                : CodexMonitor.SendViaCli(ready.Exe,candidate,msg,SetLog,startAuthorized,ready);
            timing.Mark(DispatchPhase.TransportReturned);
            DiagnosticExport.Note("DISPATCH_RESULT","target=" + timing.DiagnosticTarget + " transport=" + result);
            if (result == QueueSubmission.NotSubmitted)
            {
                timing.Outcome="NotSubmitted";
                if (!_shuttingDown) _widget.Dispatcher.Invoke(new Action(delegate
                {
                    RestoreUnsubmittedReservation(_config, candidate.Id, reservation, previousReservation);
                }));
                SetLog(Loc.T("Отправка отменена до запуска; текст сохранён: ", "Send cancelled before launch; draft kept: ",
                             "Надсилання скасовано до запуску; чернетку збережено: ") + Short(candidate.Title));
                return;
            }
            bool submitted = result == QueueSubmission.Accepted;
            long deadline = CodexMonitor.NowEpoch() + (submitted ? 18 : 0);
            do
            {
                if (_shuttingDown) return;
                if (HasReceipt(candidate, reservation))
                {
                    timing.Mark(DispatchPhase.Receipt);
                    timing.Outcome="Confirmed";
                    _widget.Dispatcher.Invoke(new Action(delegate { ConfirmReceipt(candidate, reservation); }));
                    return;
                }
                if (!submitted) break;
                Thread.Sleep(650);
            } while (CodexMonitor.NowEpoch() <= deadline);
            timing.Outcome="ReceiptUnconfirmed";
            SetLog(Loc.T("Нет подтверждения; автоматического повтора не будет: ","No receipt; will not automatically retry: ","Немає підтвердження; автоматичного повтору не буде: ") + Short(candidate.Title));
        }

        private void SetLog(string msg)
        {
            if (_shuttingDown) return;
            _widget.Dispatcher.BeginInvoke(new Action(delegate { _popup.SetLogLine(msg); }));
        }

        private static string Short(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= 26 ? s : s.Substring(0, 25) + "…";
        }

        private void PositionWidget(bool force)
        {
            if (_shuttingDown || _folderPickerOpen) return;
            IntPtr taskbarHwnd;
            Interop.RECT tbRect, trayRect;
            if (!Interop.TryGetTaskbarAnchors(out taskbarHwnd, out tbRect, out trayRect)) return;
            EnsureTaskbarHooks();

            IntPtr myHwnd = new System.Windows.Interop.WindowInteropHelper(_widget).Handle;
            if (myHwnd == IntPtr.Zero) return;

            bool isStartOverlay;
            bool hidden = Interop.IsTaskbarHiddenOrObscured(taskbarHwnd, tbRect, _config.HideInFullscreen, _hiddenForFullscreen, _myPid, out isStartOverlay);
            if (hidden)
            {
                if (!_hiddenForFullscreen || _widgetVisible || force)
                {
                    _hiddenForFullscreen = true;
                    _widgetVisible = false;
                    Interop.SetWindowPos(myHwnd, Interop.HWND_TOPMOST, 0, 0, 0, 0,
                        Interop.SWP_NOMOVE | Interop.SWP_NOSIZE | Interop.SWP_NOACTIVATE | Interop.SWP_HIDEWINDOW);
                    ClosePopup();
                }
                return;
            }
            _hiddenForFullscreen = false;

            double scale = Interop.GetTaskbarDpiScale(taskbarHwnd);
            Size dip = _widget.GetDesiredDipSize();
            int pxW = (int)Math.Round(dip.Width * scale);
            int pxH = (int)Math.Round(dip.Height * scale);
            int gap = (int)Math.Round(_config.GapPx * scale);
            int rightAnchor = Interop.FindTempTrayLeftIfOverlapping(tbRect, trayRect.Left);
            int x = rightAnchor - pxW - gap;
            int y = tbRect.Top + (tbRect.Height - pxH) / 2;

            bool wasHidden = !_widgetVisible;
            bool moved = force || x != _lastX || y != _lastY || pxW != _lastW || pxH != _lastH || taskbarHwnd != _lastTaskbarHwnd;
            bool needTop = wasHidden || force || !Interop.IsWindowAboveAnother(myHwnd, taskbarHwnd);
            if (!moved && !needTop) return;

            _lastX = x; _lastY = y; _lastW = pxW; _lastH = pxH; _lastTaskbarHwnd = taskbarHwnd; _widgetVisible = true;
            if (wasHidden)
            {
                // Move & size WHILE hidden first, then reveal atomically in 1 frame (0 ms, no 100 ms artificial delay!)
                if (moved)
                {
                    Interop.SetWindowPos(myHwnd, Interop.HWND_TOPMOST, x, y, pxW, pxH,
                        Interop.SWP_NOACTIVATE);
                    _widget.UpdateLayout();
                }
                Interop.SetWindowPos(myHwnd, Interop.HWND_TOPMOST, 0, 0, 0, 0,
                    Interop.SWP_NOMOVE | Interop.SWP_NOSIZE | Interop.SWP_NOACTIVATE | Interop.SWP_SHOWWINDOW);
            }
            else
            {
                uint flags = Interop.SWP_NOACTIVATE;
                if (!moved) flags |= Interop.SWP_NOMOVE | Interop.SWP_NOSIZE;
                Interop.SetWindowPos(myHwnd, Interop.HWND_TOPMOST, x, y, pxW, pxH, flags);
            }
        }

        private void PositionPopup()
        {
            if (_popup.IsPromptEditorOpen||_popup.IsRecipientHeightTransitionActive) return;
            IntPtr taskbarHwnd;
            Interop.RECT tbRect, trayRect;
            if (!Interop.TryGetTaskbarAnchors(out taskbarHwnd, out tbRect, out trayRect)) return;
            double scale = Interop.GetTaskbarDpiScale(taskbarHwnd);

            _popup.UpdateLayout();
            double pw = _popup.ActualWidth;
            double ph = _popup.ActualHeight;
            if (pw <= 10 || ph <= 10)
            {
                FrameworkElement root = _popup.Content as FrameworkElement;
                if (root != null)
                {
                    double targetW = _popup.Width > 0 ? _popup.Width : 368;
                    root.Measure(new Size(targetW, double.PositiveInfinity));
                    pw = targetW;
                    ph = Math.Ceiling(root.DesiredSize.Height);
                }
            }
            if (pw <= 10) pw = 368;
            if (ph <= 10) ph = 640;

            // Clamp the changing-height popup to the taskbar monitor's usable rectangle
            // after tab changes and message-editor resizing (also handles taskbar at the top).
            var work = System.Windows.Forms.Screen.FromHandle(taskbarHwnd).WorkingArea;
            double workLeftDip = work.Left / scale;
            double workRightDip = work.Right / scale;
            double workTopDip = work.Top / scale;
            double workBottomDip = work.Bottom / scale;

            // Align popup card directly above the CodexTray pill (matching TempTray!), compensating for 12px shadow margin
            double left = workRightDip - pw - 8;
            if (_widget != null)
            {
                IntPtr wHwnd = new System.Windows.Interop.WindowInteropHelper(_widget).Handle;
                Interop.RECT wr;
                if (wHwnd != IntPtr.Zero && Interop.GetWindowRect(wHwnd, out wr) && wr.Right > wr.Left && wr.Bottom <= tbRect.Bottom + 10)
                    left = (wr.Right / scale) - pw + 12;
            }
            if (left + pw > workRightDip - 4) left = workRightDip - pw - 4;
            if (left < workLeftDip + 2) left = workLeftDip + 2;

            bool taskbarAtTop = tbRect.Bottom <= work.Top + 2;
            _popup.SetPopupAnchor(taskbarAtTop,work.Top,work.Bottom);
            double top = taskbarAtTop ? workTopDip + 2 : workBottomDip - ph;
            top = Math.Max(workTopDip + 2, Math.Min(top, workBottomDip - ph));

            if (Math.Abs(_popup.Left - left) > 0.5) _popup.Left = left;
            if (Math.Abs(_popup.Top - top) > 0.5) _popup.Top = top;
        }

        private void TogglePopup()
        {
            if (_shuttingDown || _folderPickerOpen) return;
            _widget.CloseOpenMenu();
            if (_popup.IsVisible) { ClosePopup(); return; }
            // Explicit left clicks must not be discarded just because the user
            // rapidly switched surfaces. Native outside-focus dismissals are
            // separately scoped to other processes and outside the widget.

            _popup.UpdateSnapshot(_lastSnapshot);
            CheckForUpdatesAsync(false);
            if (!_popupPositionedOnce)
            {
                // Keep invisible & off-screen during WPF's very first HWND creation so it never flashes at (0,0)
                _popup.Opacity = 0;
                _popup.Left = -10000;
                _popup.Top = -10000;
                _popup.Show();
                _popup.UpdateLayout();
                _popup.UpdateSnapshot(_lastSnapshot);
                PositionPopup();
                _popup.Opacity = 1;
                _popupPositionedOnce = true;
            }
            else
            {
                PositionPopup();
                _popup.Show();
                _popup.UpdateLayout();
                _popup.UpdateSnapshot(_lastSnapshot); // refresh bar widths using ActualWidth after layout
                PositionPopup();
            }
            IntPtr pHwnd = new System.Windows.Interop.WindowInteropHelper(_popup).Handle;
            if (pHwnd != IntPtr.Zero) Interop.SetForegroundWindow(pHwnd);
            _popup.Activate();
            _popupOpenedUtc = DateTime.UtcNow;
            // Clear buffered Escape press bit before polling in CheckPopupDismiss
            Interop.GetAsyncKeyState(Interop.VK_ESCAPE);
            _wasLeftDown = true;
            _wasRightDown = (Interop.GetAsyncKeyState(Interop.VK_RBUTTON) & 0x8000) != 0;
            _wasMidDown = (Interop.GetAsyncKeyState(Interop.VK_MBUTTON) & 0x8000) != 0;
            _popupOpenedFg = Interop.GetForegroundWindow();
            _widget.SetPopupOpen(true);
            _dismissTimer.Start();
        }

        private void ClosePopup()
        {
            // Do not hide the integrated editor or discard an in-progress edit.
            if (_popup.IsPromptEditorOpen) return;
            _dismissTimer.Stop();
            if (_popup.IsVisible)
            {
                _popup.FlushPendingInputs();
                _popup.Hide();
            }
            _widget.SetPopupOpen(false);
        }

        private void CheckPopupDismiss(object sender, EventArgs e)
        {
            if (!_popup.IsVisible) { _dismissTimer.Stop(); return; }
            if (_popup.IsPromptEditorOpen) { _promptEditorWasOpen = true; return; }
            if (_promptEditorWasOpen)
            {
                _promptEditorWasOpen = false;
                _popupOpenedUtc = DateTime.UtcNow;
                _wasLeftDown = (Interop.GetAsyncKeyState(Interop.VK_LBUTTON) & 0x8000) != 0;
                _wasRightDown = (Interop.GetAsyncKeyState(Interop.VK_RBUTTON) & 0x8000) != 0;
                _wasMidDown = (Interop.GetAsyncKeyState(Interop.VK_MBUTTON) & 0x8000) != 0;
                _popupOpenedFg = Interop.GetForegroundWindow();
                PositionPopup();
                return;
            }
            if ((Interop.GetAsyncKeyState(Interop.VK_ESCAPE) & 0x8000) != 0) { ClosePopup(); return; }

            // Foreground switch dismiss with 260ms grace (TempTray v1.4.4 fix); keep open during screenshot tools!
            IntPtr curFg = Interop.GetForegroundWindow();
            if (Interop.IsScreenshotOverlay(curFg)) return;
            if (_popupOpenedFg != IntPtr.Zero && curFg != IntPtr.Zero && curFg != _popupOpenedFg &&
                (DateTime.UtcNow - _popupOpenedUtc).TotalMilliseconds >= 260)
            {
                uint fgPid;
                Interop.GetWindowThreadProcessId(curFg, out fgPid);
                if (fgPid != _myPid) { ClosePopup(); return; }
            }

            bool leftDown = (Interop.GetAsyncKeyState(Interop.VK_LBUTTON) & 0x8000) != 0;
            bool rightDown = (Interop.GetAsyncKeyState(Interop.VK_RBUTTON) & 0x8000) != 0;
            bool midDown = (Interop.GetAsyncKeyState(Interop.VK_MBUTTON) & 0x8000) != 0;
            bool newClick = (leftDown && !_wasLeftDown) || (rightDown && !_wasRightDown) || (midDown && !_wasMidDown);
            _wasLeftDown = leftDown;
            _wasRightDown = rightDown;
            _wasMidDown = midDown;

            if (newClick && (DateTime.UtcNow - _popupOpenedUtc).TotalMilliseconds >= 160)
            {
                Interop.POINT pt;
                if (Interop.GetCursorPos(out pt))
                {
                    IntPtr pHwnd = new System.Windows.Interop.WindowInteropHelper(_popup).Handle;
                    IntPtr wHwnd = new System.Windows.Interop.WindowInteropHelper(_widget).Handle;
                    Interop.RECT pr, wr;
                    Interop.GetWindowRect(pHwnd, out pr);
                    Interop.GetWindowRect(wHwnd, out wr);
                    bool inPopup = pt.X >= pr.Left && pt.X <= pr.Right && pt.Y >= pr.Top && pt.Y <= pr.Bottom;
                    bool inWidget = pt.X >= wr.Left && pt.X <= wr.Right && pt.Y >= wr.Top && pt.Y <= wr.Bottom;
                    if (!inPopup && !inWidget) ClosePopup();
                }
            }
        }

        private void TriggerSelfUpdate()
        {
            if (Interlocked.CompareExchange(ref _checkingUpdateFlag, 1, 0) != 0) return;
            _popup.SetUpdateProgress(true, "↓ 0%");
            _popup.SetLogLine(Loc.T("Скачиваю обновление…", "Downloading update…"));
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                string tmpExe = null;
                try
                {
                    tmpExe = UpdateChecker.DownloadAndVerifyLatestExe(delegate(int pct)
                    {
                        _widget.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (!_shuttingDown) _popup.SetUpdateProgress(true, "↓ " + pct + "%");
                        }));
                    }, true, out err);

                    if (string.IsNullOrEmpty(tmpExe))
                    {
                        _widget.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (!_shuttingDown)
                            {
                                _popup.SetUpdateProgress(false, null);
                                _popup.SetLogLine(Loc.T("Ошибка обновления: ", "Update failed: ") + (err ?? "network"));
                            }
                        }));
                        return;
                    }

                    string replErr;
                    if (!UpdateChecker.LaunchSelfReplace(tmpExe, out replErr))
                    {
                        try { if (File.Exists(tmpExe)) File.Delete(tmpExe); } catch { }
                        _widget.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (!_shuttingDown)
                            {
                                _popup.SetUpdateProgress(false, null);
                                _popup.SetLogLine(Loc.T("Не удалось применить: ", "Install failed: ") + (replErr ?? "error"));
                            }
                        }));
                        return;
                    }

                    _widget.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _popup.SetUpdateProgress(true, "↻ …");
                        _popup.SetLogLine(Loc.T("Перезапускаю CodexTray…", "Restarting CodexTray…"));
                        Shutdown();
                    }));
                }
                catch (Exception ex)
                {
                    try { if (!string.IsNullOrEmpty(tmpExe) && File.Exists(tmpExe)) File.Delete(tmpExe); } catch { }
                    _widget.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (!_shuttingDown)
                        {
                            _popup.SetUpdateProgress(false, null);
                            _popup.SetLogLine(Loc.T("Ошибка обновления: ", "Update failed: ") + ex.Message);
                        }
                    }));
                }
                finally { Interlocked.Exchange(ref _checkingUpdateFlag, 0); }
            });
        }

        private void CheckForUpdatesAsync(bool force)
        {
            if (_shuttingDown) return;
            if (!force)
            {
                if (!string.IsNullOrEmpty(_foundUpdateTag)) return;
                if ((DateTime.UtcNow - _lastUpdateCheckUtc).TotalMinutes < 10.0) return;
            }
            if (Interlocked.CompareExchange(ref _checkingUpdateFlag, 1, 0) != 0) return;
            _lastUpdateCheckUtc = DateTime.UtcNow;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string tag, url;
                    if (UpdateChecker.TryCheckLatest(out tag, out url) && !_shuttingDown)
                    {
                        _foundUpdateTag = tag;
                        _widget.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (!_shuttingDown) _popup.SetUpdateAvailable(tag, url);
                        }));
                    }
                }
                catch { }
                finally { Interlocked.Exchange(ref _checkingUpdateFlag, 0); }
            });
        }

        private void Shutdown()
        {
            if (_shuttingDown) return;
            _shuttingDown = true;
            try { _pollTimer.Stop(); _posTimer.Stop(); _delayedSyncTimer.Stop(); _dismissTimer.Stop(); _updateTimer.Stop(); } catch { }
            try { if (_fgHook != IntPtr.Zero) Interop.UnhookWinEvent(_fgHook); } catch { }
            try { if (_minHook != IntPtr.Zero) Interop.UnhookWinEvent(_minHook); } catch { }
            try { if (_cloakHook != IntPtr.Zero) Interop.UnhookWinEvent(_cloakHook); } catch { }
            try { if (_tbShowHook != IntPtr.Zero) Interop.UnhookWinEvent(_tbShowHook); } catch { }
            try { if (_tbLocHook != IntPtr.Zero) Interop.UnhookWinEvent(_tbLocHook); } catch { }
            try { _popup.Close(); _widget.Close(); } catch { }
            try { _exitSignal.Close(); } catch { }
            _app.Shutdown();
        }
    }
}
