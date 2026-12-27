using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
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
        private string _lastChromeStyle;
        private string _lastContentKey;
        private string _lastTipKey;

        private ContextMenu _openMenu;
        private Window _activeMenuBackdrop;

        public event Action TogglePopupRequested;
        public event Action LayoutChanged;
        public event Action DockSideChanged;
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
                // Prevent child rebuilds (Children.Clear) from swallowing clicks mid-press (TempTray v1.4.4 fix)
                IsHitTestVisible = false
            };

            _pillBorder = new Border
            {
                CornerRadius = new CornerRadius(9),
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
            UpdateVisualContent(true);
            UpdatePillChrome();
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
            UpdateTooltip();
        }

        public void ApplyConfigChanges()
        {
            _lastChromeValid = false;
            _lastContentKey = null;
            _lastTipKey = null;
            UpdateVisualContent(true);
            UpdatePillChrome();
            UpdateSizeForMode();
            UpdateTooltip();
        }

        public Size GetDesiredDipSize()
        {
            WidgetLayoutMode mode = _config.GetLayoutMode();
            double h = mode == WidgetLayoutMode.Horizontal ? 38 : 40;
            if (mode == WidgetLayoutMode.Horizontal)
                return new Size(_config.ShowLabels ? 174 : 132, h);
            if (mode == WidgetLayoutMode.Compact)
                return new Size(64, h);
            return new Size(_config.ShowLabels ? 96 : 74, h);
        }

        private void UpdateSizeForMode()
        {
            Size sz = GetDesiredDipSize();
            Width = sz.Width;
            Height = sz.Height;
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
            ShowContextMenu();
        }

        public void CloseOpenMenu()
        {
            if (_openMenu != null) { try { _openMenu.IsOpen = false; } catch { } _openMenu = null; }
            if (_activeMenuBackdrop != null) { try { _activeMenuBackdrop.Close(); } catch { } _activeMenuBackdrop = null; }
        }

        private void ShowContextMenu()
        {
            CloseOpenMenu();
            ContextMenu menu = new ContextMenu();
            menu.Background = Theme.FreezeBrush(_palette.PopupBg);
            menu.BorderBrush = Theme.FreezeBrush(_palette.PopupBorder);
            menu.BorderThickness = new Thickness(1);
            menu.Foreground = Theme.FreezeBrush(_palette.ValueText);
            menu.Padding = new Thickness(4);
            menu.Style = BuildFluentMenuStyle();

            AddMenuItem(menu, Loc.T("Открыть панель CodexTray", "Open CodexTray panel"), false, delegate { if (TogglePopupRequested != null) TogglePopupRequested(); });
            AddMenuItem(menu, Loc.T("Продолжить выбранные сейчас", "Continue selected now"), false, delegate { if (ContinueNowRequested != null) ContinueNowRequested(); });
            menu.Items.Add(MakeSeparator());

            WidgetLayoutMode mode = _config.GetLayoutMode();
            AddMenuItem(menu, Loc.T("Вид: 1 строка", "Layout: Single row"), mode == WidgetLayoutMode.Horizontal, delegate
            {
                _config.SetLayoutMode(WidgetLayoutMode.Horizontal); _config.Save(); ApplyConfigChanges();
                if (LayoutChanged != null) LayoutChanged();
            });
            AddMenuItem(menu, Loc.T("Вид: 2 строки", "Layout: Two rows"), mode == WidgetLayoutMode.Stacked, delegate
            {
                _config.SetLayoutMode(WidgetLayoutMode.Stacked); _config.Save(); ApplyConfigChanges();
                if (LayoutChanged != null) LayoutChanged();
            });
            AddMenuItem(menu, Loc.T("Вид: Компактный", "Layout: Compact"), mode == WidgetLayoutMode.Compact, delegate
            {
                _config.SetLayoutMode(WidgetLayoutMode.Compact); _config.Save(); ApplyConfigChanges();
                if (LayoutChanged != null) LayoutChanged();
            });

            menu.Items.Add(MakeSeparator());
            AddMenuItem(menu, Loc.T("Позиция: Слева внизу", "Dock: Bottom-left"), _config.IsDockLeft(), delegate
            {
                _config.DockSide = "left"; _config.Save();
                if (DockSideChanged != null) DockSideChanged();
            });
            AddMenuItem(menu, Loc.T("Позиция: У трея (рядом с TempTray)", "Dock: Near tray"), !_config.IsDockLeft(), delegate
            {
                _config.DockSide = "tray"; _config.Save();
                if (DockSideChanged != null) DockSideChanged();
            });

            AddMenuItem(menu, Loc.T("Настроить фон и цвет…", "Customize background…"), false, delegate
            {
                if (ColorDialogRequested != null) ColorDialogRequested();
            });
            AddMenuItem(menu, Loc.T("Скрывать в играх (fullscreen)", "Hide in fullscreen"), _config.HideInFullscreen, delegate
            {
                _config.HideInFullscreen = !_config.HideInFullscreen; _config.Save();
                if (SettingsChanged != null) SettingsChanged();
            });
            AddMenuItem(menu, Loc.T("Подписи (5ч / 7д)", "Show labels (5h / 7d)"), _config.ShowLabels, delegate
            {
                _config.ShowLabels = !_config.ShowLabels; _config.Save(); ApplyConfigChanges();
                if (SettingsChanged != null) SettingsChanged();
            });

            menu.Items.Add(MakeSeparator());
            AddMenuItem(menu, Loc.T("Язык: Русский", "Language: Russian"), Loc.IsRu, delegate
            {
                _config.Language = "ru"; Loc.SetLanguage("ru"); _config.Save(); ApplyConfigChanges();
                if (LanguageChanged != null) LanguageChanged();
            });
            AddMenuItem(menu, Loc.T("Язык: English", "Language: English"), !Loc.IsRu, delegate
            {
                _config.Language = "en"; Loc.SetLanguage("en"); _config.Save(); ApplyConfigChanges();
                if (LanguageChanged != null) LanguageChanged();
            });

            AddMenuItem(menu, Loc.T("Автозапуск с Windows", "Launch at startup"), Interop.IsAutostartEnabled(), delegate
            {
                Interop.SetAutostart(!Interop.IsAutostartEnabled());
                if (SettingsChanged != null) SettingsChanged();
            });
            AddMenuItem(menu, Loc.T("♥ Поддержать проект", "♥ Support project"), false, delegate
            {
                if (SupportRequested != null) SupportRequested();
            });
            menu.Items.Add(MakeSeparator());
            AddMenuItem(menu, Loc.T("Выход", "Exit"), false, delegate
            {
                if (ExitRequested != null) ExitRequested();
            });

            _openMenu = menu;
            menu.Closed += delegate { _openMenu = null; };
            menu.PlacementTarget = this;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            menu.IsOpen = true;
        }

        private Style BuildFluentMenuStyle()
        {
            Style st = new Style(typeof(ContextMenu));
            ControlTemplate ct = new ControlTemplate(typeof(ContextMenu));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, Theme.FreezeBrush(_palette.PopupBg));
            bd.SetValue(Border.BorderBrushProperty, Theme.FreezeBrush(_palette.PopupBorder));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            bd.SetValue(Border.PaddingProperty, new Thickness(4));
            FrameworkElementFactory sp = new FrameworkElementFactory(typeof(StackPanel));
            sp.SetValue(StackPanel.IsItemsHostProperty, true);
            bd.AppendChild(sp);
            ct.VisualTree = bd;
            st.Setters.Add(new Setter(ContextMenu.TemplateProperty, ct));
            return st;
        }

        private void AddMenuItem(ContextMenu menu, string text, bool isChecked, Action onClick)
        {
            MenuItem mi = new MenuItem();
            mi.Header = (isChecked ? "●  " : "    ") + text;
            mi.Foreground = Theme.FreezeBrush(isChecked ? _palette.Accent : _palette.ValueText);
            mi.FontFamily = Theme.UiFont;
            mi.FontSize = 12;
            mi.Padding = new Thickness(8, 5, 14, 5);
            mi.Background = Brushes.Transparent;
            mi.Cursor = Cursors.Hand;

            Style st = new Style(typeof(MenuItem));
            ControlTemplate ct = new ControlTemplate(typeof(MenuItem));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.PaddingProperty, new Thickness(8, 5, 14, 5));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            bd.AppendChild(cp);
            ct.VisualTree = bd;
            Trigger hover = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, Theme.FreezeBrush(_palette.ButtonHoverBg), "bd"));
            ct.Triggers.Add(hover);
            st.Setters.Add(new Setter(MenuItem.TemplateProperty, ct));
            mi.Style = st;

            mi.Click += delegate { if (onClick != null) onClick(); };
            menu.Items.Add(mi);
        }

        private Separator MakeSeparator()
        {
            return new Separator
            {
                Margin = new Thickness(8, 3, 8, 3),
                Background = Theme.FreezeBrush(_palette.Divider),
                Height = 1
            };
        }

        private void UpdatePillChrome()
        {
            bool alert = _snapshot.WeeklyBlocked || _snapshot.AnySelectedLimit5h || (_snapshot.HasRateLimits && _snapshot.Remaining5hPct <= 10.0);
            string style = _config.GetEffectivePillStyle();
            if (_lastChromeValid && _lastChromeHover == _hovered && _lastChromeOpen == _popupOpen &&
                _lastChromeAlert == alert && _lastChromeLight == _isLight && _lastChromeStyle == style)
                return;

            _lastChromeValid = true;
            _lastChromeHover = _hovered;
            _lastChromeOpen = _popupOpen;
            _lastChromeAlert = alert;
            _lastChromeLight = _isLight;
            _lastChromeStyle = style;

            Color bg = _palette.PillBg;
            Color bd = _palette.PillBorder;
            bool showBorder = _config.PillShowBorder;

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
                bd = _palette.Accent;
                showBorder = true;
            }
            else if (_hovered)
            {
                if (style == "transparent") bg = _palette.PillHoverBg;
                bd = _palette.PillHoverBorder;
                showBorder = true;
            }
            else if (alert)
            {
                // Subtle clean tinted border instead of a loud solid orange outline
                bd = _snapshot.WeeklyBlocked
                    ? Color.FromArgb(0x70, 0xF8, 0x71, 0x71)
                    : Color.FromArgb(0x55, 0xF5, 0x9E, 0x0B);
                showBorder = (style != "transparent");
            }

            _pillBorder.Background = Theme.FreezeBrush(bg);
            _pillBorder.BorderBrush = Theme.FreezeBrush(showBorder ? bd : Colors.Transparent);
            _pillBorder.BorderThickness = new Thickness(showBorder ? 1 : 0);
        }

        private void UpdateVisualContent(bool force)
        {
            int rem5 = (int)Math.Round(_snapshot.Remaining5hPct);
            int rem7 = (int)Math.Round(_snapshot.RemainingWeeklyPct);
            long now = CodexMonitor.NowEpoch();
            long secsLeft = (_snapshot.EffectiveResetEpoch.HasValue && _snapshot.EffectiveResetEpoch.Value > now)
                ? (_snapshot.EffectiveResetEpoch.Value - now) : 0;
            string cd = _snapshot.HasRateLimits && _snapshot.EffectiveResetEpoch.HasValue
                ? Theme.FormatCompactCountdown(secsLeft) : "—";
            string key = string.Format("{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}",
                _config.GetLayoutMode(), _config.ShowLabels, _isLight, Loc.IsRu,
                _snapshot.HasRateLimits, rem5, rem7, cd,
                (_snapshot.WeeklyBlocked ? "W" : (_snapshot.AnySelectedLimit5h ? "L" : (_snapshot.AnySelectedWorking ? "R" : "I"))));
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
            Color quotaColor = has ? Theme.GetQuotaColor(rem5, isLight) : pal.MutedText;
            Color stateColor = snap.WeeklyBlocked
                ? Color.FromRgb(0xEF, 0x44, 0x44)
                : (snap.AnySelectedLimit5h
                    ? Color.FromRgb(0xF5, 0x9E, 0x0B)
                    : (snap.AnySelectedWorking ? Color.FromRgb(0x38, 0xBD, 0xF8) : quotaColor));

            string pct5 = has ? (Math.Round(rem5).ToString("0") + "%") : "—%";
            long now = CodexMonitor.NowEpoch();
            string cd = (has && snap.EffectiveResetEpoch.HasValue)
                ? Theme.FormatCompactCountdown(Math.Max(0, snap.EffectiveResetEpoch.Value - now)) : "—";
            string pct7 = has ? (Math.Round(snap.RemainingWeeklyPct).ToString("0") + "%") : "—%";

            // Use dark text if pill style is explicitly "light"
            string ps = cfg.GetEffectivePillStyle();
            Color textCol = ps == "light" ? Color.FromRgb(0x11, 0x18, 0x27) : (ps == "dark" ? Color.FromRgb(0xF5, 0xF6, 0xFA) : pal.ValueText);
            Color labelCol = ps == "light" ? Color.FromRgb(0x4B, 0x55, 0x63) : (ps == "dark" ? Color.FromRgb(0x9C, 0xA3, 0xB4) : pal.LabelText);

            WidgetLayoutMode mode = cfg.GetLayoutMode();

            if (mode == WidgetLayoutMode.Horizontal)
            {
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 10, 0) };
                FrameworkElement icon = Theme.CreateCodexIcon(17, pal.Accent, Colors.White);
                icon.Margin = new Thickness(0, 0, 7, 0);
                row.Children.Add(icon);

                if (cfg.ShowLabels)
                {
                    row.Children.Add(new TextBlock
                    {
                        Text = Loc.T("5ч ", "5h "),
                        FontFamily = Theme.UiFont, FontSize = 11.2,
                        Foreground = Theme.FreezeBrush(labelCol), VerticalAlignment = VerticalAlignment.Center
                    });
                }

                row.Children.Add(new TextBlock
                {
                    Text = pct5,
                    FontFamily = Theme.UiFont, FontSize = 12.6, FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.FreezeBrush(quotaColor), VerticalAlignment = VerticalAlignment.Center
                });

                row.Children.Add(new Border
                {
                    Width = 1, Height = 14, Margin = new Thickness(8, 0, 8, 0),
                    Background = Theme.FreezeBrush(pal.Divider), VerticalAlignment = VerticalAlignment.Center
                });

                row.Children.Add(new Ellipse
                {
                    Width = 6, Height = 6, Fill = Theme.FreezeBrush(stateColor),
                    Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center
                });

                row.Children.Add(new TextBlock
                {
                    Text = cd,
                    FontFamily = Theme.UiFont, FontSize = 11.6,
                    Foreground = Theme.FreezeBrush(textCol), VerticalAlignment = VerticalAlignment.Center
                });

                host.Children.Add(row);
            }
            else if (mode == WidgetLayoutMode.Stacked)
            {
                StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 1, 8, 1) };

                StackPanel r1 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
                r1.Children.Add(new Border
                {
                    Width = 3, Height = 11, CornerRadius = new CornerRadius(1.5),
                    Background = Theme.FreezeBrush(quotaColor), Margin = new Thickness(0, 0, 5, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                if (cfg.ShowLabels)
                {
                    r1.Children.Add(new TextBlock
                    {
                        Text = Loc.T("5ч ", "5h "),
                        FontFamily = Theme.UiFont, FontSize = 9.8, Foreground = Theme.FreezeBrush(labelCol),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }
                r1.Children.Add(new TextBlock
                {
                    Text = pct5,
                    FontFamily = Theme.UiFont, FontSize = 10.6, FontWeight = FontWeights.SemiBold,
                    Foreground = Theme.FreezeBrush(textCol), VerticalAlignment = VerticalAlignment.Center
                });
                sp.Children.Add(r1);

                StackPanel r2 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 1, 0, 0) };
                r2.Children.Add(new Border
                {
                    Width = 3, Height = 11, CornerRadius = new CornerRadius(1.5),
                    Background = Theme.FreezeBrush(stateColor), Margin = new Thickness(0, 0, 5, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                if (cfg.ShowLabels)
                {
                    r2.Children.Add(new TextBlock
                    {
                        Text = Loc.T("7д ", "7d "),
                        FontFamily = Theme.UiFont, FontSize = 9.8, Foreground = Theme.FreezeBrush(labelCol),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }
                r2.Children.Add(new TextBlock
                {
                    Text = cfg.ShowLabels ? pct7 : cd,
                    FontFamily = Theme.UiFont, FontSize = 10.4,
                    Foreground = Theme.FreezeBrush(textCol), VerticalAlignment = VerticalAlignment.Center
                });
                sp.Children.Add(r2);

                host.Children.Add(sp);
            }
            else
            {
                StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 1, 7, 1) };
                StackPanel r1 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                r1.Children.Add(new Border
                {
                    Width = 3, Height = 11, CornerRadius = new CornerRadius(1.5),
                    Background = Theme.FreezeBrush(quotaColor), Margin = new Thickness(0, 0, 4, 0),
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
                    Text = cd,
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

            if (!_snapshot.HasRateLimits)
            {
                ToolTip = Loc.T("CodexTray — нет данных о лимитах", "CodexTray — no limit data yet");
                return;
            }
            string resetStr = _snapshot.EffectiveResetEpoch.HasValue
                ? CodexMonitor.EpochToLocal(_snapshot.EffectiveResetEpoch.Value).ToString("HH:mm:ss")
                : "—";
            ToolTip = Loc.T(
                string.Format("CodexTray\n5ч лимит: осталось {0:0}%\nНедельный: осталось {1:0}%\nСброс в {2}",
                    _snapshot.Remaining5hPct, _snapshot.RemainingWeeklyPct, resetStr),
                string.Format("CodexTray\n5h limit: {0:0}% left\nWeekly: {1:0}% left\nResets at {2}",
                    _snapshot.Remaining5hPct, _snapshot.RemainingWeeklyPct, resetStr));
        }
    }
}
