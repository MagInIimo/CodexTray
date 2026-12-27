using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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

            if (args != null && args.Length > 0)
            {
                string cmd = args[0].ToLowerInvariant();
                if (cmd == "--gen-icon" && args.Length >= 2)
                {
                    IconGenerator.Generate(args[1]);
                    return 0;
                }
                if (cmd == "--preview" && args.Length >= 2)
                {
                    return RenderPreviews(args[1]);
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
                if (cmd == "--startup")
                {
                    if (!Interop.IsAutostartEnabled()) return 0;
                }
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

        private static int RenderPreviews(string outDir)
        {
            Directory.CreateDirectory(outDir);
            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            AppConfig cfg = new AppConfig();
            CodexSnapshot snap = new CodexSnapshot();
            snap.HasRateLimits = true;
            snap.Used5hPct = 66;
            snap.Reset5hEpoch = CodexMonitor.NowEpoch() + 4 * 3600 + 38 * 60;
            snap.UsedWeeklyPct = 11;
            snap.ResetWeeklyEpoch = CodexMonitor.NowEpoch() + 6 * 86400;
            snap.PlanType = "plus";
            snap.EffectiveResetEpoch = snap.Reset5hEpoch;
            snap.AnySelectedWorking = true;
            snap.Remaining5hHistory = new float[] { 98, 94, 89, 86, 82, 75, 70, 65, 59, 53, 47, 41, 34 };
            snap.Threads.Add(new ThreadInfo { Id = "11111111-1111-1111-1111-111111111111", Title = "Refactor API caching layer", Project = "api-service", State = ThreadStateKind.Working });
            snap.Threads.Add(new ThreadInfo { Id = "22222222-2222-2222-2222-222222222222", Title = "Build responsive dashboard UI", Project = "web-app", State = ThreadStateKind.Limit5h });
            snap.Threads.Add(new ThreadInfo { Id = "33333333-3333-3333-3333-333333333333", Title = "Fix database migration script", Project = "backend", State = ThreadStateKind.Completed });
            cfg.SelectedThreadIds = new List<string> { "11111111-1111-1111-1111-111111111111" };

            // RU Popup
            Loc.SetLanguage("ru");
            cfg.Message = "продолжай";
            PopupWindow popRu = new PopupWindow(cfg, false);
            popRu.SetUpdateAvailable("v1.1.0", UpdateChecker.LatestReleasePageUrl);
            popRu.UpdateSnapshot(snap);
            popRu.SetLogLine("Отслеживаю 1 чат · сброс в 10:23:26");
            SaveElementPng((FrameworkElement)popRu.Content, 420, 0, Path.Combine(outDir, "popup_dark.png"));

            // EN Popup
            Loc.SetLanguage("en");
            cfg.Message = "continue";
            PopupWindow popEn = new PopupWindow(cfg, false);
            popEn.SetUpdateAvailable("v1.1.0", UpdateChecker.LatestReleasePageUrl);
            popEn.UpdateSnapshot(snap);
            popEn.SetLogLine("Monitoring 1 chat · reset at 10:23:26");
            SaveElementPng((FrameworkElement)popEn.Content, 420, 0, Path.Combine(outDir, "popup_en.png"));

            // Support dialog RU & EN
            Loc.SetLanguage("ru");
            SaveElementPng((FrameworkElement)PopupWindow.BuildSupportDialogContent(false, null), 486, 0, Path.Combine(outDir, "support_dialog.png"));
            Loc.SetLanguage("en");
            SaveElementPng((FrameworkElement)PopupWindow.BuildSupportDialogContent(false, null), 486, 0, Path.Combine(outDir, "support_dialog_en.png"));

            // Pills
            Loc.SetLanguage("en");
            SavePillPreview(cfg, snap, WidgetLayoutMode.Horizontal, Path.Combine(outDir, "widget_horizontal.png"));
            SavePillPreview(cfg, snap, WidgetLayoutMode.Stacked, Path.Combine(outDir, "widget_stacked.png"));
            SavePillPreview(cfg, snap, WidgetLayoutMode.Compact, Path.Combine(outDir, "widget_compact.png"));

            return 0;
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
        private readonly DispatcherTimer _dismissTimer;

        private CodexSnapshot _lastSnapshot = new CodexSnapshot();
        private bool _hiddenForFullscreen;
        private bool _widgetVisible;
        private bool _sending;
        private bool _calibrating;
        private bool _shuttingDown;
        private int _pollingFlag;
        private string _codexExe;
        private IntPtr _fgHook;
        private Interop.WinEventDelegate _fgHookProc;
        private DateTime _popupOpenedUtc = DateTime.MinValue;
        private DateTime _popupClosedUtc = DateTime.MinValue;
        private IntPtr _popupOpenedFg = IntPtr.Zero;
        private bool _wasLeftDown;
        private bool _wasRightDown;
        private bool _wasMidDown;
        private int _lastX = int.MinValue;
        private int _lastY = int.MinValue;
        private int _lastW = int.MinValue;
        private int _lastH = int.MinValue;
        private DateTime _lastPollUtc = DateTime.MinValue;
        private readonly Dictionary<string, long> _retryAfterEpoch = new Dictionary<string, long>();
        private readonly Dictionary<string, int> _retryCount = new Dictionary<string, int>();

        public CodexTrayApp()
        {
            _config = AppConfig.Load();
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

            _widget.TogglePopupRequested += TogglePopup;
            _widget.LayoutChanged += delegate { PositionWidget(true); };
            _widget.SettingsChanged += delegate { if (_popup.IsVisible) _popup.UpdateSnapshot(_lastSnapshot); };
            _widget.LanguageChanged += OnLanguageChanged;
            _widget.SupportRequested += ShowSupport;
            _widget.ColorDialogRequested += ShowColorDialog;
            _widget.ContinueNowRequested += delegate { TriggerManualSend(); };
            _widget.TaskbarRecreated += delegate { PositionWidget(true); };
            _widget.DisplayChanged += delegate { PositionWidget(true); };
            _widget.ThemeChanged += delegate { _popup.SetTheme(Interop.IsSystemLightTheme()); };
            _widget.ExitRequested += Shutdown;

            _popup.LayoutChanged += delegate { _widget.ApplyConfigChanges(); PositionWidget(true); PositionPopup(); };
            _popup.SettingsChanged += delegate { _widget.ApplyConfigChanges(); };
            _popup.LanguageChanged += OnLanguageChanged;
            _popup.RefreshThreadsRequested += delegate { DoPoll(true); };
            _popup.ContinueNowRequested += delegate { TriggerManualSend(); };
            _popup.CalibrateRequested += StartCalibration;
            _popup.TestPointRequested += TestComposerPoint;
            _popup.SupportRequested += ShowSupport;
            _popup.ColorDialogRequested += ShowColorDialog;
            _popup.ExitRequested += Shutdown;

            _popup.KeyDown += delegate(object s, System.Windows.Input.KeyEventArgs e)
            {
                if (e.Key == System.Windows.Input.Key.Escape) ClosePopup();
            };
            _popup.Activated += delegate
            {
                IntPtr h = new System.Windows.Interop.WindowInteropHelper(_popup).Handle;
                if (h != IntPtr.Zero) _popupOpenedFg = h;
            };
            _popup.Deactivated += delegate
            {
                // Grace period avoids Windows async foreground race closing popup immediately on open (TempTray v1.4.4 fix)
                if (_popup.IsVisible && (DateTime.UtcNow - _popupOpenedUtc).TotalMilliseconds >= 180)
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

            _posTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _posTimer.Tick += delegate { PositionWidget(false); };

            _dismissTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            _dismissTimer.Tick += CheckPopupDismiss;
        }

        public int Run()
        {
            _lastSnapshot = _monitor.Poll(_config, true);
            if ((_config.SelectedThreadIds == null || _config.SelectedThreadIds.Count == 0) && _lastSnapshot.Threads.Count > 0)
            {
                _config.SelectedThreadIds = new List<string> { _lastSnapshot.Threads[0].Id };
                _config.Save();
                _lastSnapshot = _monitor.Poll(_config, false);
            }
            _widget.UpdateSnapshot(_lastSnapshot);

            _widget.Show();
            PositionWidget(true);

            _fgHookProc = OnWinEvent;
            _fgHook = Interop.SetWinEventHook(
                Interop.EVENT_SYSTEM_FOREGROUND, Interop.EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, _fgHookProc, 0, 0,
                Interop.WINEVENT_OUTOFCONTEXT | Interop.WINEVENT_SKIPOWNPROCESS);

            _pollTimer.Start();
            _posTimer.Start();

            ThreadPool.QueueUserWorkItem(delegate { _codexExe = CodexMonitor.FindBundledCodexExe(); });
            ThreadPool.QueueUserWorkItem(delegate
            {
                string tag, url;
                if (UpdateChecker.TryCheckLatest(out tag, out url))
                {
                    _widget.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _popup.SetUpdateAvailable(tag, url);
                    }));
                }
            });

            _app.Run();
            return 0;
        }

        private void OnWinEvent(IntPtr hHook, uint ev, IntPtr hwnd, int obj, int child, uint tid, uint time)
        {
            if (_shuttingDown) return;
            _widget.Dispatcher.BeginInvoke(new Action(delegate
            {
                PositionWidget(false);
                if (_popup.IsVisible && (DateTime.UtcNow - _popupOpenedUtc).TotalMilliseconds >= 260)
                {
                    uint fgPid;
                    Interop.GetWindowThreadProcessId(hwnd, out fgPid);
                    if (fgPid != _myPid) ClosePopup();
                }
            }));
        }

        private void OnLanguageChanged()
        {
            _widget.ApplyConfigChanges();
            _popup.RebuildForLanguage();
            PositionWidget(true);
            if (_popup.IsVisible) PositionPopup();
        }

        private void ShowSupport()
        {
            ClosePopup();
            PopupWindow.ShowSupportDialog(Interop.IsSystemLightTheme());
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
                catch { }
                finally { Interlocked.Exchange(ref _pollingFlag, 0); }
            });
        }

        private void ApplyPollSnapshot(CodexSnapshot snap)
        {
            _lastSnapshot = snap;
            _widget.UpdateSnapshot(snap);
            if (_popup.IsVisible) _popup.UpdateSnapshot(snap);

            if (_sending || !_config.AutoEnabled || snap.WeeklyBlocked) return;
            long now = CodexMonitor.NowEpoch();
            HashSet<string> sel = new HashSet<string>(_config.SelectedThreadIds ?? new List<string>());
            List<ThreadInfo> ready = new List<ThreadInfo>();

            for (int i = 0; i < snap.Threads.Count; i++)
            {
                ThreadInfo ti = snap.Threads[i];
                if (!sel.Contains(ti.Id)) continue;
                if (ti.InProgress || ti.State == ThreadStateKind.LongLimit) continue;
                if (_config.OnlyOnLimit && ti.State != ThreadStateKind.Limit5h) continue;

                long? eff = CodexMonitor.ComputeEffectiveReset(ti, snap);
                if (!eff.HasValue || now < eff.Value + _config.BufferSec) continue;

                long retryAfter;
                if (_retryAfterEpoch.TryGetValue(ti.Id, out retryAfter) && now < retryAfter) continue;
                int attempts;
                if (_retryCount.TryGetValue(ti.Id, out attempts) && attempts >= 3) continue;

                SentRecord prev;
                if (_config.SentHistory != null && _config.SentHistory.TryGetValue(ti.Id, out prev))
                {
                    bool same = (!string.IsNullOrEmpty(ti.LastCompleteTs) && prev.CompleteTs == ti.LastCompleteTs) ||
                                (string.IsNullOrEmpty(ti.LastCompleteTs) && prev.ResetEpoch == eff.Value);
                    if (same) continue;
                }
                ready.Add(ti);
            }

            if (ready.Count > 0)
            {
                TriggerBatchSend(ready, Loc.T("сброс 5ч лимита", "5h limit reset"), snap.EffectiveResetEpoch);
            }
        }

        private void TriggerManualSend()
        {
            if (_sending) return;
            HashSet<string> sel = new HashSet<string>(_config.SelectedThreadIds ?? new List<string>());
            List<ThreadInfo> targets = new List<ThreadInfo>();
            for (int i = 0; i < _lastSnapshot.Threads.Count; i++)
            {
                if (sel.Contains(_lastSnapshot.Threads[i].Id))
                    targets.Add(_lastSnapshot.Threads[i]);
            }
            if (targets.Count == 0)
            {
                _popup.SetLogLine(Loc.T("Отметь галочкой хотя бы один чат", "Select at least one chat first"));
                return;
            }
            TriggerBatchSend(targets, Loc.T("ручной запуск", "manual trigger"), null);
        }

        private void TriggerBatchSend(List<ThreadInfo> targets, string reason, long? resetEpoch)
        {
            if (_sending || targets.Count == 0) return;
            _sending = true;
            _popup.SetSendingState(true);
            string msg = string.IsNullOrWhiteSpace(_config.Message) ? Loc.T("продолжай", "continue") : _config.Message.Trim();
            string method = _config.SendMethod ?? "ui";
            SetLog(Loc.T("Отправляю «" + msg + "» (" + reason + ")…", "Sending \"" + msg + "\" (" + reason + ")…"));

            ThreadPool.QueueUserWorkItem(delegate
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    ThreadInfo ti = targets[i];
                    ThreadInfo before = _monitor.RefreshSingleThread(ti);
                    string prevStarted = before.LastStartedTs;
                    string prevUserMsg = before.LastUserMsgTs;
                    string completeTs = before.LastCompleteTs;

                    bool ok = method == "cli"
                        ? CodexMonitor.SendViaCli(_codexExe, ti, msg, SetLog)
                        : CodexMonitor.SendViaUi(ti, _config, msg, SetLog);

                    if (!ok)
                    {
                        int n = 0;
                        _retryCount.TryGetValue(ti.Id, out n);
                        n++;
                        _retryCount[ti.Id] = n;
                        _retryAfterEpoch[ti.Id] = CodexMonitor.NowEpoch() + 60;
                        SetLog(n >= 3
                            ? (Loc.T("✖ Остановлено после 3 попыток: ", "✖ Stopped after 3 retries: ") + Short(ti.Title))
                            : (Loc.T(string.Format("✖ Ошибка ({0}/3), повтор через 60с: ", n), string.Format("✖ Failed ({0}/3), retry in 60s: ", n)) + Short(ti.Title)));
                        continue;
                    }

                    // Strictly verify whether Codex actually received the message (user_message OR task_started)
                    bool confirmed = false;
                    long deadline = CodexMonitor.NowEpoch() + 18;
                    while (CodexMonitor.NowEpoch() < deadline)
                    {
                        Thread.Sleep(1200);
                        ThreadInfo after = _monitor.RefreshSingleThread(ti);
                        bool gotStarted = !string.IsNullOrEmpty(after.LastStartedTs) && after.LastStartedTs != prevStarted;
                        bool gotUserMsg = !string.IsNullOrEmpty(after.LastUserMsgTs) && after.LastUserMsgTs != prevUserMsg;
                        if (gotStarted || gotUserMsg)
                        {
                            confirmed = true;
                            break;
                        }
                    }

                    if (!confirmed)
                    {
                        int n = 0;
                        _retryCount.TryGetValue(ti.Id, out n);
                        n++;
                        _retryCount[ti.Id] = n;
                        _retryAfterEpoch[ti.Id] = CodexMonitor.NowEpoch() + 60;
                        SetLog(n >= 2
                            ? (Loc.T("✖ Не подтверждено (2 попытки): ", "✖ Not confirmed (2 tries): ") + Short(ti.Title))
                            : (Loc.T("⚠ Не подтверждено, повтор через 60с: ", "⚠ Not confirmed, retrying in 60s: ") + Short(ti.Title)));
                        continue;
                    }

                    _retryCount.Remove(ti.Id);
                    _retryAfterEpoch.Remove(ti.Id);
                    SentRecord rec = new SentRecord();
                    rec.ResetEpoch = resetEpoch.HasValue ? resetEpoch.Value : CodexMonitor.NowEpoch();
                    rec.CompleteTs = completeTs;
                    if (_config.SentHistory == null) _config.SentHistory = new Dictionary<string, SentRecord>();
                    _config.SentHistory[ti.Id] = rec;
                    _config.Save();

                    SetLog(Loc.T("✔ Отправлено и подтверждено: ", "✔ Sent & confirmed: ") + Short(ti.Title));
                    Thread.Sleep(500);
                }

                _widget.Dispatcher.BeginInvoke(new Action(delegate
                {
                    _sending = false;
                    _popup.SetSendingState(false);
                    DoPoll(true);
                }));
            });
        }

        private void StartCalibration()
        {
            if (_calibrating) return;
            _calibrating = true;
            _popup.SetCalibratingState(true);
            SetLog(Loc.T("Кликни в поле «Работайте с Codex» (10 сек)…", "Click inside Codex composer box (10s)…"));

            ThreadPool.QueueUserWorkItem(delegate
            {
                IntPtr hwnd = Interop.FindCodexDesktopWindow();
                if (hwnd == IntPtr.Zero)
                {
                    FinishCalibration(false, 0, 0, Loc.T("Окно Codex не найдено", "Codex window not found"));
                    return;
                }
                ClosePopupAsync();
                Interop.FocusWindow(hwnd);
                while ((Interop.GetAsyncKeyState(Interop.VK_LBUTTON) & 0x8000) != 0) Thread.Sleep(40);
                long deadline = CodexMonitor.NowEpoch() + 10;
                while (CodexMonitor.NowEpoch() < deadline)
                {
                    if ((Interop.GetAsyncKeyState(Interop.VK_LBUTTON) & 0x8000) != 0)
                    {
                        Interop.POINT pt;
                        Interop.GetCursorPos(out pt);
                        Interop.RECT r;
                        Interop.GetWindowRect(hwnd, out r);
                        if (pt.X >= r.Left && pt.X <= r.Right && pt.Y >= r.Top && pt.Y <= r.Bottom)
                        {
                            int ox = r.Right - pt.X;
                            int oy = r.Bottom - pt.Y;
                            FinishCalibration(true, ox, oy, Loc.T(
                                string.Format("Сохранено: {0}px справа, {1}px снизу", ox, oy),
                                string.Format("Saved: {0}px right, {1}px bottom", ox, oy)));
                        }
                        else
                        {
                            FinishCalibration(false, 0, 0, Loc.T("Клик вне окна Codex — отменено", "Clicked outside Codex — cancelled"));
                        }
                        return;
                    }
                    Thread.Sleep(30);
                }
                FinishCalibration(false, 0, 0, Loc.T("Время калибровки вышло", "Calibration timed out"));
            });
        }

        private void FinishCalibration(bool ok, int ox, int oy, string msg)
        {
            _widget.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (ok)
                {
                    _config.OffsetFromRight = ox;
                    _config.OffsetFromBottom = oy;
                    _config.Calibrated = true;
                    _config.Save();
                }
                _calibrating = false;
                _popup.SetCalibratingState(false);
                SetLog(msg);
            }));
        }

        private void TestComposerPoint()
        {
            string tid = (_config.SelectedThreadIds != null && _config.SelectedThreadIds.Count > 0)
                ? _config.SelectedThreadIds[0] : (_lastSnapshot.Threads.Count > 0 ? _lastSnapshot.Threads[0].Id : null);
            ClosePopup();
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (!string.IsNullOrEmpty(tid)) CodexMonitor.OpenThreadDeepLink(tid);
                Thread.Sleep(1100);
                IntPtr hwnd = Interop.FindCodexDesktopWindow();
                if (hwnd == IntPtr.Zero) { SetLog(Loc.T("Окно Codex не найдено", "Codex window not found")); return; }
                if (!Interop.FocusWindow(hwnd)) { SetLog(Loc.T("Нет фокуса на Codex", "Cannot focus Codex")); return; }
                Interop.RECT r; Interop.GetWindowRect(hwnd, out r);
                Interop.SetCursorPos(r.Right - _config.OffsetFromRight, r.Bottom - _config.OffsetFromBottom);
                SetLog(Loc.T("Курсор наведён — проверь поле ввода", "Cursor moved — verify composer spot"));
            });
        }

        private void SetLog(string msg)
        {
            _widget.Dispatcher.BeginInvoke(new Action(delegate { _popup.SetLogLine(msg); }));
        }

        private void ClosePopupAsync()
        {
            _widget.Dispatcher.BeginInvoke(new Action(ClosePopup));
        }

        private static string Short(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= 26 ? s : s.Substring(0, 25) + "…";
        }

        private void PositionWidget(bool force)
        {
            if (_shuttingDown) return;
            IntPtr taskbarHwnd;
            Interop.RECT tbRect, trayRect;
            if (!Interop.TryGetTaskbarAnchors(out taskbarHwnd, out tbRect, out trayRect)) return;

            IntPtr myHwnd = new System.Windows.Interop.WindowInteropHelper(_widget).Handle;
            if (myHwnd == IntPtr.Zero) return;

            bool hidden = Interop.IsTaskbarHiddenOrObscured(taskbarHwnd, tbRect, _config.HideInFullscreen, _hiddenForFullscreen, _myPid);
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

            bool moved = (x != _lastX || y != _lastY || pxW != _lastW || pxH != _lastH);
            bool needTop = !_widgetVisible || force || !Interop.IsWindowAboveAnother(myHwnd, taskbarHwnd);
            if (!moved && !needTop) return;

            _lastX = x; _lastY = y; _lastW = pxW; _lastH = pxH; _widgetVisible = true;
            Interop.SetWindowPos(myHwnd, Interop.HWND_TOPMOST, x, y, pxW, pxH,
                Interop.SWP_NOACTIVATE | Interop.SWP_SHOWWINDOW);
        }

        private void PositionPopup()
        {
            IntPtr taskbarHwnd;
            Interop.RECT tbRect, trayRect;
            if (!Interop.TryGetTaskbarAnchors(out taskbarHwnd, out tbRect, out trayRect)) return;
            double scale = Interop.GetTaskbarDpiScale(taskbarHwnd);

            _popup.UpdateLayout();
            double pw = _popup.ActualWidth > 0 ? _popup.ActualWidth : 420;
            double ph = _popup.ActualHeight > 0 ? _popup.ActualHeight : 640;

            double tbLeftDip = tbRect.Left / scale;
            double tbRightDip = tbRect.Right / scale;
            double tbTopDip = tbRect.Top / scale;

            double left = tbRightDip - pw - 8;
            if (left + pw > tbRightDip - 4) left = tbRightDip - pw - 4;
            if (left < tbLeftDip + 2) left = tbLeftDip + 2;

            double top = tbTopDip - ph + 6;
            if (top < 6) top = 6;

            _popup.Left = left;
            _popup.Top = top;
        }

        private void TogglePopup()
        {
            if (_popup.IsVisible) { ClosePopup(); return; }
            if ((DateTime.UtcNow - _popupClosedUtc).TotalMilliseconds < 160) return;

            _popup.UpdateSnapshot(_lastSnapshot);
            _popup.Show();
            _popup.UpdateLayout();
            PositionPopup();
            IntPtr pHwnd = new System.Windows.Interop.WindowInteropHelper(_popup).Handle;
            if (pHwnd != IntPtr.Zero) Interop.SetForegroundWindow(pHwnd);
            _popup.Activate();
            _popupOpenedUtc = DateTime.UtcNow;
            _wasLeftDown = true;
            _wasRightDown = (Interop.GetAsyncKeyState(Interop.VK_RBUTTON) & 0x8000) != 0;
            _wasMidDown = (Interop.GetAsyncKeyState(Interop.VK_MBUTTON) & 0x8000) != 0;
            _popupOpenedFg = Interop.GetForegroundWindow();
            _widget.SetPopupOpen(true);
            _dismissTimer.Start();
        }

        private void ClosePopup()
        {
            _dismissTimer.Stop();
            if (_popup.IsVisible)
            {
                _popup.Hide();
                _popupClosedUtc = DateTime.UtcNow;
            }
            _widget.SetPopupOpen(false);
        }

        private void CheckPopupDismiss(object sender, EventArgs e)
        {
            if (!_popup.IsVisible) { _dismissTimer.Stop(); return; }
            if ((Interop.GetAsyncKeyState(Interop.VK_ESCAPE) & 0x8000) != 0) { ClosePopup(); return; }

            // Foreground switch dismiss with 260ms grace (TempTray v1.4.4 fix)
            IntPtr curFg = Interop.GetForegroundWindow();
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

        private void Shutdown()
        {
            if (_shuttingDown) return;
            _shuttingDown = true;
            try { _pollTimer.Stop(); _posTimer.Stop(); _dismissTimer.Stop(); } catch { }
            try { if (_fgHook != IntPtr.Zero) Interop.UnhookWinEvent(_fgHook); } catch { }
            try { _popup.Close(); _widget.Close(); } catch { }
            try { _exitSignal.Close(); } catch { }
            _app.Shutdown();
        }
    }
}
