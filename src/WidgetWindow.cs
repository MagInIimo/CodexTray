using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace CodexTray
{
    // UI-thread generation gate; latest click wins even when a context menu
    // creation is queued on the Dispatcher. No native focus or input simulation.
    internal sealed class TrayMenuTransition
    {
        private int _generation;
        internal bool Pending { get; private set; }
        internal int Begin() { Pending=true; return ++_generation; }
        internal void Cancel() { ++_generation; Pending=false; }
        internal bool TryCommit(int token)
        {
            if (!Pending || token!=_generation) return false;
            Pending=false; return true;
        }
    }

    public sealed class WidgetWindow : Window
    {
        private readonly AppConfig _config;
        private Palette _palette;
        private bool _isLight;
        private bool _hovered;
        private bool _popupOpen;
        private CodexSnapshot _snapshot = new CodexSnapshot();
        private readonly Border _pillBorder;
        private readonly Grid _contentHost;
        private readonly ToolTip _styledToolTip;
        private readonly Border _tooltipBorder;
        private readonly TextBlock _tooltipText;
        private readonly uint _taskbarCreatedMsg;
        private readonly uint _tempTrayDockUpdatedMsg;

        private bool _lastChromeValid;
        private bool _lastChromeHover;
        private bool _lastChromeOpen;
        private bool _lastChromeAlert;
        private bool _lastChromeLight;
        private bool _lastChromeBorder;
        private string _lastChromeStyle;
        private string _lastContentKey;
        private ImageSource _lastPillPortrait;
        private string _lastTipKey;
        private Size _cachedSize;
        private string _cachedSizeKey;

        private ContextMenu _openMenu;
        private System.Windows.Threading.DispatcherTimer _menuDismissTimer;
        private IntPtr _menuOpenFg;
        private DateTime _menuOpenedUtc = DateTime.MinValue;
        private readonly TrayMenuTransition _menuTransition = new TrayMenuTransition();
        internal Func<bool> PrepareContextMenu { get; set; }
        private bool _wasLeftDown;
        private bool _wasRightDown;
        private bool _wasMidDown;
        private uint _myPid;

        public event Action TogglePopupRequested;
        public event Action LayoutChanged;
        public event Action SettingsChanged;
        public event Action LanguageChanged;
        public event Action SupportRequested;
        public event Action ExportDiagnosticsRequested;
        public event Action SelectCodexFolderRequested;
        public event Action ColorDialogRequested;
        public event Action ContinueNowRequested;
        public event Action TaskbarRecreated;
        public event Action DockAnchorUpdated;
        public event Action DisplayChanged;
        public event Action ThemeChanged;
        public event Action ExitRequested;

        public WidgetWindow(AppConfig config, bool isLight)
        {
            _config = config;
            _isLight = isLight;
            _palette = Palette.Create(isLight);
            _taskbarCreatedMsg = Interop.RegisterWindowMessage("TaskbarCreated");
            _tempTrayDockUpdatedMsg = Interop.RegisterWindowMessage(Interop.MSG_TEMPTRAY_UPDATED);

            Title = "CodexTray";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            // alpha=1 keeps the entire rectangular widget bounds (edges & corners) clickable/hoverable
            Background = Theme.FreezeBrush(Color.FromArgb(0x01, 0x00, 0x00, 0x00));
            Cursor = Cursors.Hand;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            _contentHost = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Stretch,
                // Prevent child rebuilds from swallowing clicks mid-press (TempTray v1.4.4 fix)
                IsHitTestVisible = false
            };

            _pillBorder = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Child = _contentHost,
                Cursor = Cursors.Hand,
                UseLayoutRounding = true,
                SnapsToDevicePixels = true
            };

            Content = _pillBorder;

            ToolTipService.SetInitialShowDelay(this, 450);
            ToolTipService.SetBetweenShowDelay(this, 0);
            ToolTipService.SetShowDuration(this, 12000);
            ToolTipService.SetPlacement(this, System.Windows.Controls.Primitives.PlacementMode.Top);
            ToolTipService.SetVerticalOffset(this, -6);

            _tooltipText = new TextBlock
            {
                FontFamily = Theme.UiFont,
                FontSize = 11.0,
                Foreground = Theme.FreezeBrush(_palette.ValueText)
            };
            TextOptions.SetTextFormattingMode(_tooltipText, TextFormattingMode.Ideal);
            _tooltipBorder = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = Theme.FreezeBrush(_palette.PopupBg),
                BorderBrush = Theme.FreezeBrush(_palette.PopupBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                Child = _tooltipText
            };
            _styledToolTip = new ToolTip
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                HasDropShadow = false,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Top,
                VerticalOffset = -6,
                Content = _tooltipBorder
            };
            ToolTip = _styledToolTip;

            _myPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            _menuDismissTimer = new System.Windows.Threading.DispatcherTimer(
                System.Windows.Threading.DispatcherPriority.Input, Dispatcher);
            _menuDismissTimer.Interval = TimeSpan.FromMilliseconds(35);
            _menuDismissTimer.Tick += OnMenuDismissTick;

            Closed += delegate { _menuDismissTimer.Stop(); };

            MouseEnter += delegate { _hovered = true; UpdatePillChrome(); };
            MouseLeave += delegate { _hovered = false; UpdatePillChrome(); };
            PreviewMouseLeftButtonDown += OnLeftClick;
            MouseRightButtonUp += OnRightClick;
            SourceInitialized += OnSourceInitialized;

            UpdateVisualContent(true);
            UpdatePillChrome();
            UpdateSizeForMode();
            UpdateTooltip();
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            Interop.ApplyToolWindowStyles(hwnd);
            HwndSource src = HwndSource.FromHwnd(hwnd);
            if (src != null) src.AddHook(WndProc);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Interop.WM_MOUSEACTIVATE)
            {
                handled = true;
                return new IntPtr(Interop.MA_NOACTIVATE);
            }
            if (_taskbarCreatedMsg != 0 && (uint)msg == _taskbarCreatedMsg)
            {
                if (TaskbarRecreated != null) TaskbarRecreated();
            }
            if (_tempTrayDockUpdatedMsg != 0 && (uint)msg == _tempTrayDockUpdatedMsg)
            {
                if (DockAnchorUpdated != null) DockAnchorUpdated();
            }
            if (msg == Interop.WM_DISPLAYCHANGE || msg == Interop.WM_DPICHANGED)
            {
                if (DisplayChanged != null) DisplayChanged();
            }
            if (msg == Interop.WM_SETTINGCHANGE)
            {
                bool light = Interop.IsSystemLightTheme();
                if (light != _isLight)
                {
                    SetTheme(light);
                    if (ThemeChanged != null) ThemeChanged();
                }
            }
            return IntPtr.Zero;
        }

        public void SetTheme(bool isLight)
        {
            _isLight = isLight;
            _palette = Palette.Create(isLight);
            _lastChromeValid = false;
            _lastContentKey = null;
            _lastTipKey = null;
            _cachedSizeKey = null;
            if (_tooltipBorder != null)
            {
                _tooltipBorder.Background = Theme.FreezeBrush(_palette.PopupBg);
                _tooltipBorder.BorderBrush = Theme.FreezeBrush(_palette.PopupBorder);
            }
            if (_tooltipText != null)
            {
                _tooltipText.Foreground = Theme.FreezeBrush(_palette.ValueText);
            }
            UpdateVisualContent(true);
            UpdatePillChrome();
            UpdateSizeForMode();
            UpdateTooltip();
        }

        public void SetPopupOpen(bool open)
        {
            _popupOpen = open;
            UpdatePillChrome();
        }

        public void UpdateSnapshot(CodexSnapshot snap)
        {
            _snapshot = snap ?? new CodexSnapshot();
            UpdateVisualContent(false);
            UpdatePillChrome();
            UpdateSizeForMode();
            UpdateTooltip();
        }

        public void ApplyConfigChanges()
        {
            _lastChromeValid = false;
            _lastContentKey = null;
            _lastTipKey = null;
            _cachedSizeKey = null;
            UpdateVisualContent(true);
            UpdatePillChrome();
            UpdateSizeForMode();
            UpdateTooltip();
        }

        public Size GetDesiredDipSize()
        {
            WidgetLayoutMode mode = _config.GetLayoutMode();
            double h = mode == WidgetLayoutMode.Horizontal ? 38 : 40;
            int rem5 = (int)Math.Round(_config.ShowUsedQuota ? 100 - _snapshot.Remaining5hPct : _snapshot.Remaining5hPct);
            int rem7 = (int)Math.Round(_config.ShowUsedQuota ? 100 - _snapshot.RemainingWeeklyPct : _snapshot.RemainingWeeklyPct);
            string key = string.Format("{0}|{1}|{2}|{3}|{4}|{5}",
                mode, _config.ShowLabels.ToString() + "/" + _config.ShowUsedQuota, Loc.LanguageCode,
                _snapshot.HasPrimaryQuota ? rem5.ToString() : "--",
                _snapshot.HasSecondaryQuota ? rem7.ToString() : "--",
                _snapshot.EffectiveResetEpoch.HasValue ? "00:00" : "-");
            if (key == _cachedSizeKey) return _cachedSize;

            // Measure actual pill content tightly so there is zero dead horizontal padding!
            Grid host = new Grid();
            PopulateContent(host, _snapshot, _config, _palette);
            Border probe = new Border { BorderThickness = new Thickness(1), Child = host };
            probe.Measure(new Size(double.PositiveInfinity, h));
            double measuredW = Math.Ceiling(probe.DesiredSize.Width) + 2;

            _cachedSize = new Size(Math.Max(46, measuredW), h);
            _cachedSizeKey = key;
            return _cachedSize;
        }

        private void UpdateSizeForMode()
        {
            Size sz = GetDesiredDipSize();
            if (Math.Abs(Width - sz.Width) > 0.5 || Math.Abs(Height - sz.Height) > 0.5)
            {
                Width = sz.Width;
                Height = sz.Height;
                if (LayoutChanged != null) LayoutChanged();
            }
        }

        private void OnLeftClick(object sender, MouseButtonEventArgs e)
        {
            CloseOpenMenu();
            e.Handled = true;
            if (TogglePopupRequested != null) TogglePopupRequested();
        }

        private void OnRightClick(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (_menuTransition.Pending || (_openMenu != null && _openMenu.IsOpen))
            {
                CloseOpenMenu();
                return;
            }
            // Exactly one surface owns the gesture. Flush/hide the overview
            // BEFORE creating the native WPF context popup; never open a menu
            // on top of an in-progress integrated editor or modal picker.
            if (PrepareContextMenu != null && !PrepareContextMenu()) return;
            int token = _menuTransition.Begin();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,new Action(delegate
            {
                if (!_menuTransition.TryCommit(token) || !IsVisible) return;
                OpenContextMenu();
            }));
        }

        private void OpenContextMenu()
        {
            ContextMenu menu = BuildContextMenu();
            menu.PlacementTarget = _pillBorder;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            menu.VerticalOffset = -4;
            menu.HorizontalOffset = -6;
            menu.StaysOpen = false;

            menu.Opened += delegate
            {
                _openMenu = menu;
                _wasLeftDown = (Interop.GetAsyncKeyState(Interop.VK_LBUTTON) & 0x8000) != 0;
                _wasRightDown = (Interop.GetAsyncKeyState(Interop.VK_RBUTTON) & 0x8000) != 0;
                _wasMidDown = (Interop.GetAsyncKeyState(Interop.VK_MBUTTON) & 0x8000) != 0;

                PresentationSource src = PresentationSource.FromVisual(menu);
                HwndSource hs = src as HwndSource;
                if (hs != null && hs.Handle != IntPtr.Zero)
                    Interop.SetForegroundWindow(hs.Handle);
                _menuOpenFg = Interop.GetForegroundWindow();
                _menuOpenedUtc = DateTime.UtcNow;
                Interop.GetAsyncKeyState(Interop.VK_ESCAPE);
                _menuDismissTimer.Start();
            };

            menu.Closed += delegate
            {
                // A stale native Closed notification may arrive after a newer
                // menu was opened. It must not stop that newer menu's timer.
                if (_openMenu == menu) { _menuDismissTimer.Stop(); _openMenu = null; }
            };

            _openMenu = menu;
            menu.IsOpen = true;
        }

        public void CloseOpenMenu()
        {
            _menuTransition.Cancel();
            _menuDismissTimer.Stop();
            ContextMenu closing = _openMenu;
            _openMenu = null;
            if (closing != null) closing.IsOpen = false;
        }

        private void OnMenuDismissTick(object sender, EventArgs e)
        {
            if (_openMenu == null || !_openMenu.IsOpen)
            {
                _menuDismissTimer.Stop();
                return;
            }

            if ((Interop.GetAsyncKeyState(Interop.VK_ESCAPE) & 0x8000) != 0)
            {
                CloseOpenMenu();
                return;
            }

            IntPtr curFg = Interop.GetForegroundWindow();
            // Windows can momentarily report the old foreground during the
            // overview -> context-menu HWND handoff. Outside clicks and Escape
            // still close it; only ignore this brief asynchronous focus race.
            if ((DateTime.UtcNow - _menuOpenedUtc).TotalMilliseconds >= 260 && _menuOpenFg != IntPtr.Zero &&
                curFg != IntPtr.Zero && curFg != _menuOpenFg && !IsWindowOwnedByMe(curFg))
            {
                CloseOpenMenu();
                return;
            }

            bool lDown = (Interop.GetAsyncKeyState(Interop.VK_LBUTTON) & 0x8000) != 0;
            bool rDown = (Interop.GetAsyncKeyState(Interop.VK_RBUTTON) & 0x8000) != 0;
            bool mDown = (Interop.GetAsyncKeyState(Interop.VK_MBUTTON) & 0x8000) != 0;

            bool lPressed = lDown && !_wasLeftDown;
            bool rPressed = rDown && !_wasRightDown;
            bool mPressed = mDown && !_wasMidDown;

            _wasLeftDown = lDown;
            _wasRightDown = rDown;
            _wasMidDown = mDown;

            if (lPressed || rPressed || mPressed)
            {
                Interop.POINT pt;
                if (Interop.GetCursorPos(out pt))
                {
                    IntPtr hitHwnd = Interop.WindowFromPoint(pt);
                    if (!IsWindowOwnedByMe(hitHwnd))
                        CloseOpenMenu();
                }
            }
        }

        private bool IsWindowOwnedByMe(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            uint pid;
            Interop.GetWindowThreadProcessId(hwnd, out pid);
            return pid == _myPid;
        }

        // Exact TempTray-style Fluent ContextMenu with compact submenus
        private ContextMenu BuildContextMenu()
        {
            ContextMenu menu = new ContextMenu();
            menu.FontFamily = Theme.UiFont;
            menu.FontSize = 12.5;
            ApplyFluentMenuTheme(menu, _palette);

            MenuItem openItem = MakeMenuItem(Loc.T("Открыть панель", "Open panel"), false, false, _palette);
            openItem.FontWeight = FontWeights.SemiBold;
            openItem.Click += delegate { if (TogglePopupRequested != null) TogglePopupRequested(); };
            menu.Items.Add(openItem);

            menu.Items.Add(MakeSeparator(_palette));

            MenuItem viewMenu = MakeMenuItem(Loc.T("Вид виджета", "Layout"), false, false, _palette);
            WidgetLayoutMode curMode = _config.GetLayoutMode();

            MenuItem mStacked = MakeMenuItem(Loc.T("Две строки", "Two rows"), true, curMode == WidgetLayoutMode.Stacked, _palette);
            mStacked.Click += delegate
            {
                _config.SetLayoutMode(WidgetLayoutMode.Stacked); _config.Save(); ApplyConfigChanges();
                if (LayoutChanged != null) LayoutChanged();
            };
            viewMenu.Items.Add(mStacked);

            MenuItem mHoriz = MakeMenuItem(Loc.T("В одну строку", "Single row"), true, curMode == WidgetLayoutMode.Horizontal, _palette);
            mHoriz.Click += delegate
            {
                _config.SetLayoutMode(WidgetLayoutMode.Horizontal); _config.Save(); ApplyConfigChanges();
                if (LayoutChanged != null) LayoutChanged();
            };
            viewMenu.Items.Add(mHoriz);

            MenuItem mCompact = MakeMenuItem(Loc.T("Компактный", "Compact"), true, curMode == WidgetLayoutMode.Compact, _palette);
            mCompact.Click += delegate
            {
                _config.SetLayoutMode(WidgetLayoutMode.Compact); _config.Save(); ApplyConfigChanges();
                if (LayoutChanged != null) LayoutChanged();
            };
            viewMenu.Items.Add(mCompact);

            viewMenu.Items.Add(MakeSeparator(_palette));

            MenuItem mLabels = MakeMenuItem(Loc.T("Показывать подписи (5ч / 7д)", "Show labels (5h / 7d)"), true, _config.ShowLabels, _palette);
            mLabels.Click += delegate
            {
                _config.ShowLabels = !_config.ShowLabels; _config.Save(); ApplyConfigChanges();
                if (SettingsChanged != null) SettingsChanged();
            };
            viewMenu.Items.Add(mLabels);
            menu.Items.Add(viewMenu);
            MenuItem quotaMenu = MakeMenuItem(Loc.T("Проценты на виджете", "Widget percentages", "Відсотки на віджеті"), false, false, _palette);
            AddQuotaDisplayItem(quotaMenu, Loc.T("Остаток", "Remaining", "Залишок"), false);
            AddQuotaDisplayItem(quotaMenu, Loc.T("Расход", "Used", "Витрати"), true);
            menu.Items.Add(quotaMenu);

            MenuItem bgMenu = MakeMenuItem(Loc.T("Фон виджета", "Background"), false, false, _palette);
            string curStyle = _config.GetEffectivePillStyle();
            AddPillStyleItem(bgMenu, Loc.T("Прозрачный (под панель)", "Transparent (match taskbar)"), "transparent", curStyle);
            AddPillStyleItem(bgMenu, Loc.T("Полупрозрачный (стандарт)", "Subtle pill (default)"), "subtle", curStyle);
            AddPillStyleItem(bgMenu, Loc.T("Тёмный", "Dark"), "dark", curStyle);
            AddPillStyleItem(bgMenu, Loc.T("Светлый", "Light"), "light", curStyle);
            bgMenu.Items.Add(MakeSeparator(_palette));
            MenuItem bgCustom = MakeMenuItem(Loc.T("Свой цвет…", "Custom color…"), true, curStyle == "custom", _palette);
            bgCustom.Click += delegate { if (ColorDialogRequested != null) Dispatcher.BeginInvoke(ColorDialogRequested); };
            bgMenu.Items.Add(bgCustom);
            menu.Items.Add(bgMenu);

            MenuItem imageMenu = MakeMenuItem(Loc.T("Картинка без питомца","Image without a pet","Зображення без улюбленця"), false, false, _palette);
            MenuItem imageChoose = MakeMenuItem(Loc.T("Выбрать картинку…","Choose image…","Вибрати зображення…"), false, false,_palette);
            imageChoose.Click += delegate { if(!_config.MemoryOnly) Dispatcher.BeginInvoke(new Action(delegate { CustomPortrait.Choose(this); })); };
            imageMenu.Items.Add(imageChoose);
            MenuItem imageReset = MakeMenuItem(Loc.T("Сбросить картинку","Reset image","Скинути зображення"), false, false,_palette);
            imageReset.IsEnabled=CustomPortrait.HasSavedImage;
            imageReset.Click += delegate { if(!_config.MemoryOnly) Dispatcher.BeginInvoke(new Action(delegate { CustomPortrait.Reset(this); })); };
            imageMenu.Items.Add(imageReset);
            menu.Items.Add(imageMenu);

            MenuItem ivMenu = MakeMenuItem(Loc.T("Интервал обновления", "Refresh interval"), false, false, _palette);
            AddIntervalItem(ivMenu, Loc.T("1 секунда", "1 second"), 1000);
            AddIntervalItem(ivMenu, Loc.T("2 секунды", "2 seconds"), 2000);
            AddIntervalItem(ivMenu, Loc.T("5 секунд", "5 seconds"), 5000);
            menu.Items.Add(ivMenu);

            MenuItem posMenu = MakeMenuItem(Loc.T("Сдвиг от трея (", "Tray offset (") + _config.GapPx + " px)", false, false, _palette);
            MenuItem pLeft = MakeMenuItem(Loc.T("Сдвинуть левее (+6 px)", "Move left (+6 px)"), false, false, _palette);
            pLeft.Click += delegate { _config.GapPx = Math.Min(400, _config.GapPx + 6); _config.Save(); if (LayoutChanged != null) LayoutChanged(); };
            posMenu.Items.Add(pLeft);
            MenuItem pRight = MakeMenuItem(Loc.T("Сдвинуть правее (-6 px)", "Move right (-6 px)"), false, false, _palette);
            pRight.Click += delegate { _config.GapPx = Math.Max(-40, _config.GapPx - 6); _config.Save(); if (LayoutChanged != null) LayoutChanged(); };
            posMenu.Items.Add(pRight);
            MenuItem pReset = MakeMenuItem(Loc.T("По умолчанию (4 px)", "Default (4 px)"), false, false, _palette);
            pReset.Click += delegate { _config.GapPx = 4; _config.Save(); if (LayoutChanged != null) LayoutChanged(); };
            posMenu.Items.Add(pReset);
            menu.Items.Add(posMenu);

            MenuItem langMenu = MakeMenuItem(Loc.T("Язык", "Language"), false, false, _palette);
            string curLang = (_config.Language ?? "auto").ToLowerInvariant();
            if (curLang == "pt") curLang = "pt-br";
            string[] supported = Loc.SupportedLanguages;
            AddLangItem(langMenu, Loc.T("Авто (как в Windows)", "Auto (Windows)", "Авто (як у Windows)"), "auto", Array.IndexOf(supported, curLang)<0 || curLang=="auto");
            foreach(string code in supported)
                if(code!="auto") AddLangItem(langMenu,Loc.GetLanguageName(code),code,curLang==code);
            menu.Items.Add(langMenu);

            MenuItem folderMenu = MakeMenuItem(Loc.T("Папка Codex", "Codex folder"), false, false, _palette);
            MenuItem pickFolderItem = MakeMenuItem(Loc.T("Выбрать вручную…", "Choose manually…"), false, false, _palette);
            pickFolderItem.Click += delegate {
                CloseOpenMenu();
                if (SelectCodexFolderRequested != null) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,SelectCodexFolderRequested);
            };
            folderMenu.Items.Add(pickFolderItem);
            MenuItem autoFolderItem = MakeMenuItem(Loc.T("Автопоиск", "Auto-detect"), true, string.IsNullOrWhiteSpace(_config.CodexHomePath), _palette);
            autoFolderItem.Click += delegate
            {
                _config.CodexHomePath = ""; _config.Save();
                if (SettingsChanged != null) SettingsChanged();
            };
            folderMenu.Items.Add(autoFolderItem);
            menu.Items.Add(folderMenu);

            MenuItem fsItem = MakeMenuItem(Loc.T("Скрывать в полноэкранном режиме", "Hide in fullscreen"), true, _config.HideInFullscreen, _palette);
            fsItem.Click += delegate
            {
                _config.HideInFullscreen = !_config.HideInFullscreen; _config.Save();
                if (SettingsChanged != null) SettingsChanged();
            };
            menu.Items.Add(fsItem);

            menu.Items.Add(MakeSeparator(_palette));

            MenuItem autoContItem = MakeMenuItem(Loc.T("Автопродолжение", "Auto-continue"), true, _config.AutoEnabled, _palette);
            autoContItem.Click += delegate
            {
                _config.AutoEnabled = !_config.AutoEnabled; _config.Save();
                if (SettingsChanged != null) SettingsChanged();
            };
            menu.Items.Add(autoContItem);

            MenuItem contItem = MakeMenuItem(Loc.T("Продолжить выбранные сейчас", "Continue selected now"), false, false, _palette);
            contItem.Click += delegate { if (ContinueNowRequested != null) ContinueNowRequested(); };
            menu.Items.Add(contItem);

            MenuItem autoItem = MakeMenuItem(Loc.T("Автозапуск при входе", "Launch at startup"), true, Interop.IsAutostartEnabled(), _palette);
            autoItem.Click += delegate
            {
                Interop.SetAutostart(!Interop.IsAutostartEnabled());
                if (SettingsChanged != null) SettingsChanged();
            };
            menu.Items.Add(autoItem);

            MenuItem supItem = MakeMenuItem(Loc.T("Поддержать проект", "Support project"), false, false, _palette);
            supItem.Click += delegate { if (SupportRequested != null) Dispatcher.BeginInvoke(SupportRequested); };
            menu.Items.Add(supItem);
            MenuItem diagnosticsItem = MakeMenuItem(Loc.T("Выгрузить логи…", "Export diagnostic logs…", "Вивантажити журнали…"), false, false, _palette);
            diagnosticsItem.IsEnabled = !_config.MemoryOnly;
            diagnosticsItem.Click += delegate {
                if (_config.MemoryOnly) return;
                CloseOpenMenu();
                if (ExportDiagnosticsRequested != null) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, ExportDiagnosticsRequested);
            };
            menu.Items.Add(diagnosticsItem);

            menu.Items.Add(MakeSeparator(_palette));

            MenuItem exitItem = MakeMenuItem(Loc.T("Выход", "Exit"), false, false, _palette);
            exitItem.Click += delegate { if (ExitRequested != null) ExitRequested(); };
            menu.Items.Add(exitItem);

            return menu;
        }

        private void AddQuotaDisplayItem(MenuItem parent, string title, bool showUsed)
        {
            MenuItem item = MakeMenuItem(title, true, _config.ShowUsedQuota == showUsed, _palette);
            item.Click += delegate
            {
                _config.ShowUsedQuota = showUsed;
                _config.Save(); ApplyConfigChanges();
                if (LayoutChanged != null) LayoutChanged();
                if (SettingsChanged != null) SettingsChanged();
            };
            parent.Items.Add(item);
        }
        private void AddPillStyleItem(MenuItem parent, string title, string styleId, string curStyle)
        {
            MenuItem item = MakeMenuItem(title, true, curStyle == styleId, _palette);
            item.Click += delegate
            {
                _config.PillStyle = styleId; _config.Save(); ApplyConfigChanges();
                if (SettingsChanged != null) SettingsChanged();
            };
            parent.Items.Add(item);
        }

        private void AddIntervalItem(MenuItem parent, string title, int ms)
        {
            MenuItem item = MakeMenuItem(title, true, _config.IntervalMs == ms, _palette);
            item.Click += delegate
            {
                _config.IntervalMs = ms; _config.Save();
                if (SettingsChanged != null) SettingsChanged();
            };
            parent.Items.Add(item);
        }

        private void AddLangItem(MenuItem parent, string title, string code, bool isChecked)
        {
            MenuItem item = MakeMenuItem(title, true, isChecked, _palette);
            item.Click += delegate
            {
                _config.Language = code; Loc.SetLanguage(code); _config.Save(); ApplyConfigChanges();
                if (LanguageChanged != null) LanguageChanged();
            };
            parent.Items.Add(item);
        }

        private static Separator MakeSeparator(Palette pal)
        {
            Separator sep = new Separator();
            sep.Margin = new Thickness(6, 4, 6, 4);
            sep.Height = 1;
            sep.Background = Theme.FreezeBrush(pal.Divider);
            ControlTemplate tpl = new ControlTemplate(typeof(Separator));
            FrameworkElementFactory rect = new FrameworkElementFactory(typeof(Border));
            rect.SetValue(Border.HeightProperty, 1.0);
            rect.SetValue(Border.BackgroundProperty, Theme.FreezeBrush(pal.Divider));
            rect.SetValue(Border.SnapsToDevicePixelsProperty, true);
            tpl.VisualTree = rect;
            sep.Template = tpl;
            return sep;
        }

        private static void ApplyFluentMenuTheme(ContextMenu menu, Palette pal)
        {
            Color bg = pal.IsLight ? Color.FromRgb(0xF6, 0xF7, 0xFA) : Color.FromRgb(0x22, 0x25, 0x2C);
            Color bd = pal.IsLight ? Color.FromArgb(0x2E, 0x00, 0x00, 0x00) : Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF);
            ControlTemplate tpl = new ControlTemplate(typeof(ContextMenu));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.BackgroundProperty, Theme.FreezeBrush(bg));
            border.SetValue(Border.BorderBrushProperty, Theme.FreezeBrush(bd));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.PaddingProperty, new Thickness(4));
            border.SetValue(Border.MarginProperty, new Thickness(6));
            DropShadowEffect sh = new DropShadowEffect();
            sh.BlurRadius = 14;
            sh.ShadowDepth = 3;
            sh.Opacity = pal.IsLight ? 0.18 : 0.45;
            sh.Color = Colors.Black;
            border.SetValue(Border.EffectProperty, sh);

            FrameworkElementFactory stack = new FrameworkElementFactory(typeof(StackPanel));
            stack.SetValue(StackPanel.IsItemsHostProperty, true);
            stack.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Cycle);
            border.AppendChild(stack);

            tpl.VisualTree = border;
            menu.Background = Brushes.Transparent;
            menu.BorderThickness = new Thickness(0);
            menu.HasDropShadow = false;
            menu.Template = tpl;
        }

        private static MenuItem MakeMenuItem(string header, bool isCheckable, bool isChecked, Palette pal)
        {
            MenuItem mi = new MenuItem();
            mi.Header = header;
            mi.IsCheckable = isCheckable;
            mi.IsChecked = isChecked;
            mi.Foreground = Theme.FreezeBrush(pal.ValueText);
            mi.FontFamily = Theme.UiFont;
            mi.FontSize = 12.2;
            mi.Padding = new Thickness(10, 5, 14, 5);

            Color hoverBg = pal.IsLight ? Color.FromArgb(0x16, 0x00, 0x00, 0x00) : Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF);
            Color subBg = pal.IsLight ? Color.FromRgb(0xF6, 0xF7, 0xFA) : Color.FromRgb(0x22, 0x25, 0x2C);
            Color subBd = pal.IsLight ? Color.FromArgb(0x2E, 0x00, 0x00, 0x00) : Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF);

            ControlTemplate tpl = new ControlTemplate(typeof(MenuItem));
            FrameworkElementFactory root = new FrameworkElementFactory(typeof(Border));
            root.Name = "bd";
            root.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            root.SetValue(Border.BackgroundProperty, Theme.FreezeBrush(Color.FromArgb(0x01, 0x00, 0x00, 0x00)));
            root.SetValue(Border.PaddingProperty, new Thickness(6, 5, 8, 5));

            FrameworkElementFactory grid = new FrameworkElementFactory(typeof(Grid));
            FrameworkElementFactory c0 = new FrameworkElementFactory(typeof(ColumnDefinition));
            c0.SetValue(ColumnDefinition.WidthProperty, new GridLength(20));
            FrameworkElementFactory c1 = new FrameworkElementFactory(typeof(ColumnDefinition));
            c1.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
            FrameworkElementFactory c2 = new FrameworkElementFactory(typeof(ColumnDefinition));
            c2.SetValue(ColumnDefinition.WidthProperty, new GridLength(14));
            grid.AppendChild(c0);
            grid.AppendChild(c1);
            grid.AppendChild(c2);

            FrameworkElementFactory check = new FrameworkElementFactory(typeof(TextBlock));
            check.Name = "chk";
            check.SetValue(TextBlock.TextProperty, "✓");
            check.SetValue(TextBlock.FontSizeProperty, 11.5);
            check.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            check.SetValue(TextBlock.ForegroundProperty, Theme.FreezeBrush(Color.FromRgb(0x38, 0xBD, 0xF8)));
            check.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            check.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            check.SetValue(TextBlock.VisibilityProperty, Visibility.Collapsed);
            check.SetValue(Grid.ColumnProperty, 0);
            grid.AppendChild(check);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            cp.SetValue(Grid.ColumnProperty, 1);
            grid.AppendChild(cp);

            FrameworkElementFactory arrow = new FrameworkElementFactory(typeof(TextBlock));
            arrow.Name = "arr";
            arrow.SetValue(TextBlock.TextProperty, "›");
            arrow.SetValue(TextBlock.FontSizeProperty, 13.0);
            arrow.SetValue(TextBlock.ForegroundProperty, Theme.FreezeBrush(pal.MutedText));
            arrow.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            arrow.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            arrow.SetValue(TextBlock.MarginProperty, new Thickness(6, -1, 0, 0));
            arrow.SetValue(TextBlock.VisibilityProperty, Visibility.Collapsed);
            arrow.SetValue(Grid.ColumnProperty, 2);
            grid.AppendChild(arrow);

            FrameworkElementFactory pop = new FrameworkElementFactory(typeof(System.Windows.Controls.Primitives.Popup));
            pop.Name = "PART_Popup";
            pop.SetValue(System.Windows.Controls.Primitives.Popup.AllowsTransparencyProperty, true);
            pop.SetValue(System.Windows.Controls.Primitives.Popup.PlacementProperty, System.Windows.Controls.Primitives.PlacementMode.Right);
            pop.SetValue(System.Windows.Controls.Primitives.Popup.HorizontalOffsetProperty, -4.0);
            pop.SetValue(System.Windows.Controls.Primitives.Popup.VerticalOffsetProperty, -4.0);
            pop.SetValue(System.Windows.Controls.Primitives.Popup.FocusableProperty, false);
            pop.SetBinding(System.Windows.Controls.Primitives.Popup.IsOpenProperty,
                new System.Windows.Data.Binding("IsSubmenuOpen") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });

            FrameworkElementFactory subBorder = new FrameworkElementFactory(typeof(Border));
            subBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            subBorder.SetValue(Border.BackgroundProperty, Theme.FreezeBrush(subBg));
            subBorder.SetValue(Border.BorderBrushProperty, Theme.FreezeBrush(subBd));
            subBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            subBorder.SetValue(Border.PaddingProperty, new Thickness(4));
            subBorder.SetValue(Border.MarginProperty, new Thickness(6));
            DropShadowEffect subSh = new DropShadowEffect();
            subSh.BlurRadius = 14;
            subSh.ShadowDepth = 3;
            subSh.Opacity = pal.IsLight ? 0.18 : 0.45;
            subSh.Color = Colors.Black;
            subBorder.SetValue(Border.EffectProperty, subSh);

            FrameworkElementFactory subItems = new FrameworkElementFactory(typeof(StackPanel));
            subItems.SetValue(StackPanel.IsItemsHostProperty, true);
            subItems.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Cycle);
            subBorder.AppendChild(subItems);
            pop.AppendChild(subBorder);
            grid.AppendChild(pop);

            root.AppendChild(grid);
            tpl.VisualTree = root;

            Trigger tChecked = new Trigger { Property = MenuItem.IsCheckedProperty, Value = true };
            tChecked.Setters.Add(new Setter(TextBlock.VisibilityProperty, Visibility.Visible, "chk"));
            tpl.Triggers.Add(tChecked);

            Trigger tRoleSub = new Trigger { Property = MenuItem.RoleProperty, Value = MenuItemRole.SubmenuHeader };
            tRoleSub.Setters.Add(new Setter(TextBlock.VisibilityProperty, Visibility.Visible, "arr"));
            tpl.Triggers.Add(tRoleSub);

            Trigger tHighlight = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            tHighlight.Setters.Add(new Setter(Border.BackgroundProperty, Theme.FreezeBrush(hoverBg), "bd"));
            tpl.Triggers.Add(tHighlight);

            mi.Template = tpl;
            return mi;
        }

        private void UpdatePillChrome()
        {
            bool alert = _snapshot.WeeklyBlocked || _snapshot.AnySelectedLimit5h || (_snapshot.HasPrimaryQuota && _snapshot.Remaining5hPct <= 10.0);
            string style = _config.GetEffectivePillStyle();
            bool showBorder = _config.PillShowBorder;
            if (_lastChromeValid && _lastChromeHover == _hovered && _lastChromeOpen == _popupOpen &&
                _lastChromeAlert == alert && _lastChromeLight == _isLight && _lastChromeStyle == style &&
                _lastChromeBorder == showBorder)
                return;

            _lastChromeValid = true;
            _lastChromeHover = _hovered;
            _lastChromeOpen = _popupOpen;
            _lastChromeAlert = alert;
            _lastChromeLight = _isLight;
            _lastChromeStyle = style;
            _lastChromeBorder = showBorder;

            Color bg = _palette.PillBg;
            Color bd = _palette.PillBorder;

            if (style == "subtle")
            {
                bg = _isLight ? Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF);
                bd = _isLight ? Color.FromArgb(0x20, 0x00, 0x00, 0x00) : Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF);
            }
            else if (style == "transparent")
            {
                // CRITICAL: alpha=1 (visually identical to transparent) keeps the ENTIRE pill & edges clickable/hoverable!
                bg = Color.FromArgb(0x01, 0x00, 0x00, 0x00);
                bd = Colors.Transparent;
                showBorder = false;
            }
            else if (style == "dark")
            {
                bg = Color.FromArgb(0xD8, 0x16, 0x18, 0x20);
                bd = Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF);
            }
            else if (style == "light")
            {
                bg = Color.FromArgb(0xE8, 0xF8, 0xFA, 0xFC);
                bd = Color.FromArgb(0x2A, 0x00, 0x00, 0x00);
            }
            else if (style == "custom")
            {
                Color c;
                AppConfig.TryParseHexRgb(_config.PillCustomColor, out c);
                byte a = (byte)Math.Max(1, Math.Min(255, (_config.PillCustomOpacity * 255) / 100));
                bg = Color.FromArgb(a, c.R, c.G, c.B);
                bd = Color.FromArgb((byte)(showBorder ? 0x38 : 0x00), 0xFF, 0xFF, 0xFF);
            }

            if (_popupOpen)
            {
                bg = _palette.PillActiveBg;
                bd = _palette.PillHoverBorder;
                showBorder = true;
            }
            else if (_hovered)
            {
                bg = (style == "transparent") ? _palette.PillHoverBg : bg;
                bd = _palette.PillHoverBorder;
                showBorder = true;
            }
            else if (!showBorder)
            {
                bd = Colors.Transparent;
            }
            else if (alert && style != "transparent")
            {
                bd = _snapshot.WeeklyBlocked
                    ? Color.FromArgb(0x60, 0xEF, 0x44, 0x44)
                    : Color.FromArgb(0x48, 0xF5, 0x9E, 0x0B);
            }

            _pillBorder.Background = Theme.FreezeBrush(bg);
            // Keep BorderThickness constant at 1px and use alpha=1 invisible border so hover never shifts by 1px
            _pillBorder.BorderBrush = Theme.FreezeBrush(showBorder ? bd : Color.FromArgb(0x01, 0x00, 0x00, 0x00));
            _pillBorder.BorderThickness = new Thickness(1);
        }

        private void UpdateVisualContent(bool force)
        {
            int rem5 = (int)Math.Round(_config.ShowUsedQuota ? 100 - _snapshot.Remaining5hPct : _snapshot.Remaining5hPct);
            int rem7 = (int)Math.Round(_config.ShowUsedQuota ? 100 - _snapshot.RemainingWeeklyPct : _snapshot.RemainingWeeklyPct);
            string resetStr = _snapshot.HasPrimaryQuota && _snapshot.EffectiveResetEpoch.HasValue
                ? CodexMonitor.EpochToLocal(_snapshot.EffectiveResetEpoch.Value).ToString("HH:mm") : "—";
            string key = string.Format("{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}",
                _config.GetLayoutMode(), _config.ShowLabels.ToString() + "/" + _config.ShowUsedQuota, _isLight, Loc.LanguageCode,
                _snapshot.HasRateLimits.ToString() + "/" + _snapshot.HasPrimaryQuota.ToString() + "/" + _snapshot.HasSecondaryQuota.ToString(), rem5, rem7, resetStr);
            ImageSource portrait = null;
            if (!_config.MemoryOnly && _config.GetLayoutMode() == WidgetLayoutMode.Horizontal)
            {
                try
                {
                    var pet = CustomPortrait.WithFallback(CodexPet.GetCurrent());
                    if (pet != null) portrait = pet.Icon;
                }
                catch { }
            }
            if (!force && key == _lastContentKey && ReferenceEquals(portrait, _lastPillPortrait)) return;
            _lastContentKey = key;
            _lastPillPortrait = portrait;

            PopulateContent(_contentHost, _snapshot, _config, _palette, portrait);
        }

        public static void PopulateContent(Grid host, CodexSnapshot snap, AppConfig cfg, Palette pal, ImageSource portrait = null)
        {
            host.Children.Clear();
            host.RowDefinitions.Clear();
            host.ColumnDefinitions.Clear();
            host.Margin = new Thickness(0);
            bool isLight = pal.IsLight;
            bool has = snap.HasRateLimits && snap.HasPrimaryQuota;
            double rem5 = snap.Remaining5hPct;
            double rem7 = snap.RemainingWeeklyPct;
            bool has7 = snap.HasRateLimits && snap.HasSecondaryQuota;
            Color q5Color = has ? Theme.GetQuotaColor(rem5, isLight) : pal.MutedText;
            Color q7Color = has7 ? Theme.GetWeeklyColor(rem7, isLight) : pal.MutedText;

            string pct5 = has ? (Math.Round(cfg.ShowUsedQuota ? 100 - rem5 : rem5).ToString("0") + "%") : "—%";
            string resetStr = (has && snap.EffectiveResetEpoch.HasValue)
                ? CodexMonitor.EpochToLocal(snap.EffectiveResetEpoch.Value).ToString("HH:mm") : "—";
            string pct7 = has7 ? (Math.Round(cfg.ShowUsedQuota ? 100 - rem7 : rem7).ToString("0") + "%") : "—%";

            string ps = cfg.GetEffectivePillStyle();
            Color textCol = ps == "light" ? Color.FromRgb(0x11, 0x18, 0x27) : (ps == "dark" ? Color.FromRgb(0xF5, 0xF6, 0xFA) : pal.ValueText);
            Color labelCol = ps == "light" ? Color.FromRgb(0x4B, 0x55, 0x63) : (ps == "dark" ? Color.FromRgb(0x9C, 0xA3, 0xB4) : pal.LabelText);

            WidgetLayoutMode mode = cfg.GetLayoutMode();

            if (mode == WidgetLayoutMode.Horizontal)
            {
                StackPanel row = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(7, 0, 8, 0)
                };
                FrameworkElement icon;
                if (portrait != null)
                {
                    var image = new Image { Source = portrait, Width = 16, Height = 16,
                        Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
                    RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                    icon = image;
                }
                else icon = Theme.CreateCodexIcon(16, pal.Accent, Colors.White);
                icon.Margin = new Thickness(0, 0, 6, 0);
                row.Children.Add(icon);

                TextBlock q5Tb = new TextBlock { FontFamily = Theme.UiFont, VerticalAlignment = VerticalAlignment.Center };
                if (cfg.ShowLabels)
                {
                    q5Tb.Inlines.Add(new System.Windows.Documents.Run(Loc.T("5ч ", "5h "))
                    {
                        FontSize = 11.0,
                        Foreground = Theme.FreezeBrush(labelCol)
                    });
                }
                q5Tb.Inlines.Add(new System.Windows.Documents.Run(pct5)
                {
                    FontSize = 12.2,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.FreezeBrush(q5Color)
                });
                row.Children.Add(q5Tb);

                row.Children.Add(new Border
                {
                    Width = 1, Height = 13, Margin = new Thickness(7, 0, 6, 0),
                    Background = Theme.FreezeBrush(pal.Divider), VerticalAlignment = VerticalAlignment.Center
                });

                TextBlock rstTb = new TextBlock { FontFamily = Theme.UiFont, VerticalAlignment = VerticalAlignment.Center };
                rstTb.Inlines.Add(new System.Windows.Documents.Run("↻ ")
                {
                    FontSize = 11.2,
                    Foreground = Theme.FreezeBrush(labelCol)
                });
                rstTb.Inlines.Add(new System.Windows.Documents.Run(resetStr)
                {
                    FontSize = 11.6,
                    Foreground = Theme.FreezeBrush(textCol)
                });
                row.Children.Add(rstTb);

                host.Children.Add(row);
            }
            else if (mode == WidgetLayoutMode.Stacked)
            {
                // Exact TempTray two-row Grid spacing, bar size (3x10), and font sizes (10.0 / 12.0)
                host.Margin = new Thickness(cfg.ShowLabels ? 8 : 7, 2, 9, 2);
                host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

                UIElement row1 = BuildStackedPillRow(
                    q5Color,
                    cfg.ShowLabels ? Loc.T("5ч", "5h") : null,
                    pct5, labelCol, textCol);
                Grid.SetRow(row1, 0);
                host.Children.Add(row1);

                UIElement row2 = BuildStackedPillRow(
                    q7Color,
                    cfg.ShowLabels ? Loc.T("7д", "7d") : null,
                    cfg.ShowLabels ? pct7 : resetStr, labelCol, textCol);
                Grid.SetRow(row2, 1);
                host.Children.Add(row2);
            }
            else
            {
                host.Margin = new Thickness(7, 2, 7, 2);
                host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

                UIElement r1 = BuildStackedPillRow(q5Color, null, pct5, labelCol, textCol);
                Grid.SetRow(r1, 0);
                host.Children.Add(r1);

                TextBlock r2 = new TextBlock
                {
                    Text = resetStr,
                    FontFamily = Theme.UiFont, FontSize = 10.5, FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.FreezeBrush(labelCol),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetRow(r2, 1);
                host.Children.Add(r2);
            }
        }

        private static UIElement BuildStackedPillRow(Color barColor, string label, string valueText, Color labelCol, Color textCol)
        {
            Grid g = new Grid { VerticalAlignment = VerticalAlignment.Center };
            if (label != null)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 22 });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                Border bar = new Border
                {
                    Width = 3, Height = 10, CornerRadius = new CornerRadius(1.5),
                    Background = Theme.FreezeBrush(barColor),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(bar, 0);
                g.Children.Add(bar);

                TextBlock lbl = new TextBlock
                {
                    Text = label,
                    FontFamily = Theme.UiFont, FontSize = 10.0, FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.FreezeBrush(labelCol),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                Grid.SetColumn(lbl, 1);
                g.Children.Add(lbl);

                TextBlock val = new TextBlock
                {
                    Text = valueText,
                    FontFamily = Theme.UiFont, FontSize = 12.0, FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.FreezeBrush(textCol),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    // Reserve real spacing even for long localized labels and 100%.
                    Margin = new Thickness(6, -0.5, 0, 0)
                };
                Grid.SetColumn(val, 2);
                g.Children.Add(val);
                return g;
            }

            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Border b2 = new Border
            {
                Width = 3, Height = 10, CornerRadius = new CornerRadius(1.5),
                Background = Theme.FreezeBrush(barColor),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(b2, 0);
            g.Children.Add(b2);
            TextBlock v2 = new TextBlock
            {
                Text = valueText,
                FontFamily = Theme.UiFont, FontSize = 12.0, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(textCol),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, -0.5, 0, 0)
            };
            Grid.SetColumn(v2, 1);
            g.Children.Add(v2);
            return g;
        }

        private void UpdateTooltip()
        {
            string key = string.Format("{0}|{1}|{2}|{3}",
                (_snapshot.HasPrimaryQuota ? Math.Round(_config.ShowUsedQuota ? 100 - _snapshot.Remaining5hPct : _snapshot.Remaining5hPct).ToString("0") : "—"),
                (_snapshot.HasSecondaryQuota ? Math.Round(_config.ShowUsedQuota ? 100 - _snapshot.RemainingWeeklyPct : _snapshot.RemainingWeeklyPct).ToString("0") : "—"),
                _snapshot.EffectiveResetEpoch.HasValue ? _snapshot.EffectiveResetEpoch.Value : 0,
                Loc.LanguageCode) + "|" + _config.ShowUsedQuota + "|" + _snapshot.HasRateLimits + "|" + (_snapshot.EmptyReason ?? "");
            if (key == _lastTipKey) return;
            _lastTipKey = key;

            string text;
            if (!_snapshot.HasRateLimits)
            {
                if (_snapshot.EmptyReason == "no_folder")
                    text = Loc.T("CodexTray — папка Codex не найдена\nНажмите, чтобы выбрать папку вручную", "CodexTray — Codex folder not found\nClick to choose folder manually");
                else if (_snapshot.EmptyReason == "no_sessions")
                    text = Loc.T("CodexTray — чатов пока нет\nОтправьте сообщение в Codex Desktop", "CodexTray — no chats yet\nSend a message in Codex Desktop");
                else
                    text = Loc.T("CodexTray — нет данных о лимитах", "CodexTray — no limit data yet");
            }
            else
            {
                text = string.Format(_config.ShowUsedQuota ? Loc.T(
                    "CodexTray\n5ч лимит: расход {0}\nНедельный расход: {1}\nСброс в {2}",
                    "CodexTray\n5h used: {0}\nWeekly used: {1}\nResets at {2}",
                    "CodexTray\nЛіміт 5 год: витрати {0}\nТижневі витрати: {1}\nСкидання о {2}") : Loc.T(
                    "CodexTray\n5ч лимит: осталось {0}\nНедельный: осталось {1}\nСброс в {2}",
                    "CodexTray\n5h limit: {0} left\nWeekly: {1} left\nResets at {2}",
                    "CodexTray\nЛіміт на 5 год: залишилося {0}\nТижневий: залишилося {1}\nСкидання о {2}"),
                    _snapshot.HasPrimaryQuota ? Math.Round(_config.ShowUsedQuota ? 100 - _snapshot.Remaining5hPct : _snapshot.Remaining5hPct).ToString("0") + "%" : "—", _snapshot.HasSecondaryQuota ? Math.Round(_config.ShowUsedQuota ? 100 - _snapshot.RemainingWeeklyPct : _snapshot.RemainingWeeklyPct).ToString("0") + "%" : "—",
                    _snapshot.HasPrimaryQuota && _snapshot.EffectiveResetEpoch.HasValue ? CodexMonitor.EpochToLocal(_snapshot.EffectiveResetEpoch.Value).ToString("HH:mm:ss") : "—");
            }

            if (_tooltipText != null)
                _tooltipText.Text = text;
            if (_styledToolTip != null && !object.ReferenceEquals(ToolTip, _styledToolTip))
                ToolTip = _styledToolTip;
        }
    }
}
