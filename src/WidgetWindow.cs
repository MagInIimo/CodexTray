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
        private readonly uint _taskbarCreatedMsg;

        private bool _lastChromeValid;
        private bool _lastChromeHover;
        private bool _lastChromeOpen;
        private bool _lastChromeAlert;
        private bool _lastChromeLight;
        private bool _lastChromeBorder;
        private string _lastChromeStyle;
        private string _lastContentKey;
        private string _lastTipKey;
        private Size _cachedSize;
        private string _cachedSizeKey;

        private Window _openMenuWin;
        private DateTime _menuOpenedUtc = DateTime.MinValue;

        public event Action TogglePopupRequested;
        public event Action LayoutChanged;
        public event Action SettingsChanged;
        public event Action LanguageChanged;
        public event Action SupportRequested;
        public event Action ColorDialogRequested;
        public event Action ContinueNowRequested;
        public event Action TaskbarRecreated;
        public event Action DisplayChanged;
        public event Action ThemeChanged;
        public event Action ExitRequested;

        public WidgetWindow(AppConfig config, bool isLight)
        {
            _config = config;
            _isLight = isLight;
            _palette = Palette.Create(isLight);
            _taskbarCreatedMsg = Interop.RegisterWindowMessage("TaskbarCreated");

            Title = "CodexTray";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            _contentHost = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                // Prevent child rebuilds from swallowing clicks mid-press (TempTray v1.4.4 fix)
                IsHitTestVisible = false
            };

            _pillBorder = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Child = _contentHost,
                Cursor = Cursors.Hand,
                UseLayoutRounding = true,
                SnapsToDevicePixels = true
            };

            Content = _pillBorder;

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
            _cachedSizeKey = null;
            UpdateVisualContent(true);
            UpdatePillChrome();
            UpdateSizeForMode();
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
            double h = mode == WidgetLayoutMode.Horizontal ? 34 : 38;
            int rem5 = (int)Math.Round(_snapshot.Remaining5hPct);
            int rem7 = (int)Math.Round(_snapshot.RemainingWeeklyPct);
            string key = string.Format("{0}|{1}|{2}|{3}|{4}|{5}",
                mode, _config.ShowLabels, Loc.IsRu,
                _snapshot.HasRateLimits ? rem5.ToString() : "--",
                _snapshot.HasRateLimits ? rem7.ToString() : "--",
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
            ShowModernContextMenu();
        }

        public void CloseOpenMenu()
        {
            if (_openMenuWin != null)
            {
                Window w = _openMenuWin;
                _openMenuWin = null;
                try { w.Close(); } catch { }
            }
        }

        // Sleek Windows 11 Fluent floating menu window (replaces old-school WPF ContextMenu!)
        private void ShowModernContextMenu()
        {
            CloseOpenMenu();

            Window menuWin = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                Topmost = true,
                SizeToContent = SizeToContent.WidthAndHeight,
                ResizeMode = ResizeMode.NoResize,
                UseLayoutRounding = true,
                SnapsToDevicePixels = true
            };

            Border outer = new Border
            {
                Margin = new Thickness(10),
                CornerRadius = new CornerRadius(12),
                Background = Theme.FreezeBrush(_palette.PopupBg),
                BorderBrush = Theme.FreezeBrush(_palette.PopupBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6),
                MinWidth = 228,
                Effect = new DropShadowEffect
                {
                    BlurRadius = 20,
                    ShadowDepth = 4,
                    Opacity = _isLight ? 0.22 : 0.62,
                    Color = Colors.Black
                }
            };

            StackPanel sp = new StackPanel();
            outer.Child = sp;
            menuWin.Content = outer;

            // Header strip
            StackPanel hdr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 4, 8, 6) };
            FrameworkElement ico = Theme.CreateCodexIcon(15, _palette.Accent, Colors.White);
            ico.Margin = new Thickness(0, 0, 7, 0);
            hdr.Children.Add(ico);
            hdr.Children.Add(new TextBlock
            {
                Text = "CodexTray  v" + UpdateChecker.GetCurrentVersionString(),
                FontFamily = Theme.UiFont, FontSize = 11.2, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.ValueText), VerticalAlignment = VerticalAlignment.Center
            });
            sp.Children.Add(hdr);
            sp.Children.Add(MakeMenuDivider());

            AddMenuRow(sp, menuWin, Loc.T("Открыть панель", "Open panel"), false, false, delegate { if (TogglePopupRequested != null) TogglePopupRequested(); });
            AddMenuRow(sp, menuWin, Loc.T("Продолжить выбранные сейчас", "Continue selected now"), false, true, delegate { if (ContinueNowRequested != null) ContinueNowRequested(); });
            sp.Children.Add(MakeMenuDivider());

            WidgetLayoutMode mode = _config.GetLayoutMode();
            sp.Children.Add(MakeMenuCaption(Loc.T("ВИД НА ПАНЕЛИ", "TASKBAR LAYOUT")));
            AddMenuRow(sp, menuWin, Loc.T("1 строка", "Single row"), mode == WidgetLayoutMode.Horizontal, false, delegate
            {
                _config.SetLayoutMode(WidgetLayoutMode.Horizontal); _config.Save(); ApplyConfigChanges();
                if (LayoutChanged != null) LayoutChanged();
            });
            AddMenuRow(sp, menuWin, Loc.T("2 строки", "Two rows"), mode == WidgetLayoutMode.Stacked, false, delegate
            {
                _config.SetLayoutMode(WidgetLayoutMode.Stacked); _config.Save(); ApplyConfigChanges();
                if (LayoutChanged != null) LayoutChanged();
            });
            AddMenuRow(sp, menuWin, Loc.T("Компактный", "Compact"), mode == WidgetLayoutMode.Compact, false, delegate
            {
                _config.SetLayoutMode(WidgetLayoutMode.Compact); _config.Save(); ApplyConfigChanges();
                if (LayoutChanged != null) LayoutChanged();
            });
            sp.Children.Add(MakeMenuDivider());

            AddMenuRow(sp, menuWin, Loc.T("Фон и цвет виджета…", "Widget background…"), false, false, delegate
            {
                if (ColorDialogRequested != null) ColorDialogRequested();
            });
            AddMenuRow(sp, menuWin, Loc.T("Подписи (5ч / 7д)", "Show labels (5h / 7d)"), _config.ShowLabels, false, delegate
            {
                _config.ShowLabels = !_config.ShowLabels; _config.Save(); ApplyConfigChanges();
                if (SettingsChanged != null) SettingsChanged();
            });
            AddMenuRow(sp, menuWin, Loc.T("Скрывать в играх", "Hide in fullscreen"), _config.HideInFullscreen, false, delegate
            {
                _config.HideInFullscreen = !_config.HideInFullscreen; _config.Save();
                if (SettingsChanged != null) SettingsChanged();
            });
            sp.Children.Add(MakeMenuDivider());

            // Inline language switch row
            Grid langRow = new Grid { Margin = new Thickness(8, 3, 8, 3) };
            langRow.Children.Add(new TextBlock
            {
                Text = Loc.T("Язык", "Language"),
                FontFamily = Theme.UiFont, FontSize = 11.4, Foreground = Theme.FreezeBrush(_palette.MutedText),
                VerticalAlignment = VerticalAlignment.Center
            });
            Border langSeg = new Border { CornerRadius = new CornerRadius(6), Background = Theme.FreezeBrush(_palette.CardAltBg), Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Right };
            StackPanel lsp = new StackPanel { Orientation = Orientation.Horizontal };
            lsp.Children.Add(MakeMiniSeg("RU", Loc.IsRu, delegate
            {
                menuWin.Close();
                _config.Language = "ru"; Loc.SetLanguage("ru"); _config.Save(); ApplyConfigChanges();
                if (LanguageChanged != null) LanguageChanged();
            }));
            lsp.Children.Add(MakeMiniSeg("EN", !Loc.IsRu, delegate
            {
                menuWin.Close();
                _config.Language = "en"; Loc.SetLanguage("en"); _config.Save(); ApplyConfigChanges();
                if (LanguageChanged != null) LanguageChanged();
            }));
            langSeg.Child = lsp;
            langRow.Children.Add(langSeg);
            sp.Children.Add(langRow);

            AddMenuRow(sp, menuWin, Loc.T("Автозапуск с Windows", "Launch at startup"), Interop.IsAutostartEnabled(), false, delegate
            {
                Interop.SetAutostart(!Interop.IsAutostartEnabled());
                if (SettingsChanged != null) SettingsChanged();
            });
            AddMenuRow(sp, menuWin, Loc.T("♥ Поддержать проект", "♥ Support project"), false, false, delegate
            {
                if (SupportRequested != null) SupportRequested();
            });
            sp.Children.Add(MakeMenuDivider());
            AddMenuRow(sp, menuWin, Loc.T("Выход", "Exit"), false, false, delegate
            {
                if (ExitRequested != null) ExitRequested();
            });

            // Position cleanly above the pill without going off screen
            menuWin.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double mw = menuWin.DesiredSize.Width;
            double mh = menuWin.DesiredSize.Height;

            IntPtr tbHwnd; Interop.RECT tbRect, trayRect;
            if (Interop.TryGetTaskbarAnchors(out tbHwnd, out tbRect, out trayRect))
            {
                double scale = Interop.GetTaskbarDpiScale(tbHwnd);
                IntPtr wHwnd = new WindowInteropHelper(this).Handle;
                Interop.RECT wr; Interop.GetWindowRect(wHwnd, out wr);
                double left = (wr.Right / scale) - mw + 10;
                double maxRight = (tbRect.Right / scale) - mw - 2;
                if (left > maxRight) left = maxRight;
                if (left < 4) left = 4;
                double top = (tbRect.Top / scale) - mh + 6;
                if (top < 4) top = 4;
                menuWin.Left = left;
                menuWin.Top = top;
            }

            _openMenuWin = menuWin;
            _menuOpenedUtc = DateTime.UtcNow;
            menuWin.KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.Key == Key.Escape) CloseOpenMenu(); };
            menuWin.Deactivated += delegate
            {
                if ((DateTime.UtcNow - _menuOpenedUtc).TotalMilliseconds >= 120) CloseOpenMenu();
            };
            menuWin.Closed += delegate { if (_openMenuWin == menuWin) _openMenuWin = null; };
            menuWin.Show();
            menuWin.Activate();
        }

        private TextBlock MakeMenuCaption(string text)
        {
            return new TextBlock
            {
                Text = text, FontFamily = Theme.UiFont, FontSize = 9.0, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.MutedText), Margin = new Thickness(10, 4, 10, 2)
            };
        }

        private Border MakeMenuDivider()
        {
            return new Border
            {
                Height = 1, Background = Theme.FreezeBrush(_palette.Divider), Margin = new Thickness(8, 4, 8, 4)
            };
        }

        private Border MakeMiniSeg(string text, bool active, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(5),
                Background = Theme.FreezeBrush(active ? _palette.ButtonActiveBg : Colors.Transparent),
                Padding = new Thickness(8, 2, 8, 2), Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = text, FontFamily = Theme.UiFont, FontSize = 9.8,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = Theme.FreezeBrush(active ? _palette.ValueText : _palette.MutedText)
                }
            };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return b;
        }

        private void AddMenuRow(StackPanel parent, Window menuWin, string text, bool isChecked, bool accentText, Action onClick)
        {
            Border row = new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = Brushes.Transparent,
                Padding = new Thickness(8, 6, 12, 6),
                Cursor = Cursors.Hand
            };
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock chk = new TextBlock
            {
                Text = isChecked ? "✓" : "",
                FontFamily = Theme.UiFont, FontSize = 11.2, FontWeight = FontWeights.Bold,
                Foreground = Theme.FreezeBrush(_palette.Accent),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(chk, 0);
            g.Children.Add(chk);

            Color fg = accentText ? _palette.Accent : _palette.ValueText;
            TextBlock lbl = new TextBlock
            {
                Text = text, FontFamily = Theme.UiFont, FontSize = 11.6,
                FontWeight = (isChecked || accentText) ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = Theme.FreezeBrush(fg), VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 1);
            g.Children.Add(lbl);

            row.Child = g;
            row.MouseEnter += delegate { row.Background = Theme.FreezeBrush(_palette.ButtonHoverBg); };
            row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
            row.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                menuWin.Close();
                if (onClick != null) onClick();
            };
            parent.Children.Add(row);
        }

        private void UpdatePillChrome()
        {
            bool alert = _snapshot.WeeklyBlocked || _snapshot.AnySelectedLimit5h || (_snapshot.HasRateLimits && _snapshot.Remaining5hPct <= 10.0);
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
                bg = Colors.Transparent;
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
                byte a = (byte)Math.Max(0, Math.Min(255, (_config.PillCustomOpacity * 255) / 100));
                bg = Color.FromArgb(a, c.R, c.G, c.B);
                bd = Color.FromArgb((byte)(showBorder ? 0x38 : 0x00), 0xFF, 0xFF, 0xFF);
            }

            if (_popupOpen)
            {
                bg = _palette.PillActiveBg;
                bd = Color.FromArgb(0x70, _palette.Accent.R, _palette.Accent.G, _palette.Accent.B);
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
                    ? Color.FromArgb(0x60, 0xF8, 0x71, 0x71)
                    : Color.FromArgb(0x48, 0xF5, 0x9E, 0x0B);
            }

            _pillBorder.Background = Theme.FreezeBrush(bg);
            _pillBorder.BorderBrush = Theme.FreezeBrush(showBorder ? bd : Colors.Transparent);
            _pillBorder.BorderThickness = new Thickness(showBorder ? 1 : 0);
        }

        private void UpdateVisualContent(bool force)
        {
            int rem5 = (int)Math.Round(_snapshot.Remaining5hPct);
            int rem7 = (int)Math.Round(_snapshot.RemainingWeeklyPct);
            string resetStr = _snapshot.HasRateLimits && _snapshot.EffectiveResetEpoch.HasValue
                ? CodexMonitor.EpochToLocal(_snapshot.EffectiveResetEpoch.Value).ToString("HH:mm") : "—";
            string key = string.Format("{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}",
                _config.GetLayoutMode(), _config.ShowLabels, _isLight, Loc.IsRu,
                _snapshot.HasRateLimits, rem5, rem7, resetStr);
            if (!force && key == _lastContentKey) return;
            _lastContentKey = key;

            PopulateContent(_contentHost, _snapshot, _config, _palette);
        }

        public static void PopulateContent(Grid host, CodexSnapshot snap, AppConfig cfg, Palette pal)
        {
            host.Children.Clear();
            bool isLight = pal.IsLight;
            bool has = snap.HasRateLimits;
            double rem5 = snap.Remaining5hPct;
            double rem7 = snap.RemainingWeeklyPct;
            Color q5Color = has ? Theme.GetQuotaColor(rem5, isLight) : pal.MutedText;
            Color q7Color = has ? Theme.GetWeeklyColor(rem7, isLight) : pal.MutedText;

            string pct5 = has ? (Math.Round(rem5).ToString("0") + "%") : "—%";
            string resetStr = (has && snap.EffectiveResetEpoch.HasValue)
                ? CodexMonitor.EpochToLocal(snap.EffectiveResetEpoch.Value).ToString("HH:mm") : "—";
            string pct7 = has ? (Math.Round(rem7).ToString("0") + "%") : "—%";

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
                FrameworkElement icon = Theme.CreateCodexIcon(16, pal.Accent, Colors.White);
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
                StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 1, 7, 1) };

                StackPanel r1 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
                r1.Children.Add(new Border
                {
                    Width = 3, Height = 11, CornerRadius = new CornerRadius(1.5),
                    Background = Theme.FreezeBrush(q5Color), Margin = new Thickness(0, 0, 5, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                TextBlock s1Tb = new TextBlock { FontFamily = Theme.UiFont, VerticalAlignment = VerticalAlignment.Center };
                if (cfg.ShowLabels)
                {
                    s1Tb.Inlines.Add(new System.Windows.Documents.Run(Loc.T("5ч ", "5h "))
                    {
                        FontSize = 9.8,
                        Foreground = Theme.FreezeBrush(labelCol)
                    });
                }
                s1Tb.Inlines.Add(new System.Windows.Documents.Run(pct5)
                {
                    FontSize = 10.6,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.FreezeBrush(textCol)
                });
                r1.Children.Add(s1Tb);
                sp.Children.Add(r1);

                StackPanel r2 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 1, 0, 0) };
                r2.Children.Add(new Border
                {
                    Width = 3, Height = 11, CornerRadius = new CornerRadius(1.5),
                    Background = Theme.FreezeBrush(q7Color), Margin = new Thickness(0, 0, 5, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                TextBlock s2Tb = new TextBlock { FontFamily = Theme.UiFont, VerticalAlignment = VerticalAlignment.Center };
                if (cfg.ShowLabels)
                {
                    s2Tb.Inlines.Add(new System.Windows.Documents.Run(Loc.T("7д ", "7d "))
                    {
                        FontSize = 9.8,
                        Foreground = Theme.FreezeBrush(labelCol)
                    });
                }
                s2Tb.Inlines.Add(new System.Windows.Documents.Run(cfg.ShowLabels ? pct7 : resetStr)
                {
                    FontSize = 10.6,
                    Foreground = Theme.FreezeBrush(textCol)
                });
                r2.Children.Add(s2Tb);
                sp.Children.Add(r2);

                host.Children.Add(sp);
            }
            else
            {
                StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 1, 6, 1) };
                StackPanel r1 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                r1.Children.Add(new Border
                {
                    Width = 3, Height = 11, CornerRadius = new CornerRadius(1.5),
                    Background = Theme.FreezeBrush(q5Color), Margin = new Thickness(0, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                r1.Children.Add(new TextBlock
                {
                    Text = pct5,
                    FontFamily = Theme.UiFont, FontSize = 10.6, FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.FreezeBrush(textCol), VerticalAlignment = VerticalAlignment.Center
                });
                sp.Children.Add(r1);
                sp.Children.Add(new TextBlock
                {
                    Text = resetStr,
                    FontFamily = Theme.UiFont, FontSize = 9.2,
                    Foreground = Theme.FreezeBrush(labelCol), HorizontalAlignment = HorizontalAlignment.Center
                });
                host.Children.Add(sp);
            }
        }

        private void UpdateTooltip()
        {
            string key = string.Format("{0}|{1}|{2}|{3}",
                Math.Round(_snapshot.Remaining5hPct),
                Math.Round(_snapshot.RemainingWeeklyPct),
                _snapshot.EffectiveResetEpoch.HasValue ? _snapshot.EffectiveResetEpoch.Value : 0,
                Loc.IsRu);
            if (key == _lastTipKey) return;
            _lastTipKey = key;

            string text = !_snapshot.HasRateLimits
                ? Loc.T("CodexTray — нет данных о лимитах", "CodexTray — no limit data yet")
                : Loc.T(
                    string.Format("CodexTray\n5ч лимит: осталось {0:0}%\nНедельный: осталось {1:0}%\nСброс в {2}",
                        _snapshot.Remaining5hPct, _snapshot.RemainingWeeklyPct,
                        _snapshot.EffectiveResetEpoch.HasValue ? CodexMonitor.EpochToLocal(_snapshot.EffectiveResetEpoch.Value).ToString("HH:mm:ss") : "—"),
                    string.Format("CodexTray\n5h limit: {0:0}% left\nWeekly: {1:0}% left\nResets at {2}",
                        _snapshot.Remaining5hPct, _snapshot.RemainingWeeklyPct,
                        _snapshot.EffectiveResetEpoch.HasValue ? CodexMonitor.EpochToLocal(_snapshot.EffectiveResetEpoch.Value).ToString("HH:mm:ss") : "—"));

            ToolTip tt = new ToolTip
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                HasDropShadow = false,
                Content = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Background = Theme.FreezeBrush(_palette.PopupBg),
                    BorderBrush = Theme.FreezeBrush(_palette.PopupBorder),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(10, 7, 10, 7),
                    Child = new TextBlock
                    {
                        Text = text,
                        FontFamily = Theme.UiFont,
                        FontSize = 11,
                        Foreground = Theme.FreezeBrush(_palette.ValueText)
                    }
                }
            };
            ToolTip = tt;
        }
    }
}
