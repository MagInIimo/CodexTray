using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace CodexTray
{
    public sealed class PopupWindow : Window
    {
        private readonly AppConfig _config;
        private Palette _palette;
        private bool _isLight;
        private CodexSnapshot _snapshot = new CodexSnapshot();
        private string _updateTag;
        private string _statusLogText = "";
        private bool _isSending;
        private bool _isUpdating;

        private Border _rootBorder;
        private Button _updateBtn;
        private Ellipse _statusDot;
        private TextBlock _statusBadgeText;

        // Card 1: 5h & weekly limits (mirrors TempTray CPU card)
        private TextBlock _planText;
        private TextBlock _pct5Big;
        private TextBlock _resetSubText;
        private Border _bar5Track;
        private Border _bar5Fill;
        private TextBlock _mUsedText;
        private TextBlock _mWeekText;
        private TextBlock _mWeekDateText;
        private SparklineGraph _remChart;
        private Border _bar7Track;
        private Border _bar7Fill;
        private TextBlock _weekBarLeft;
        private TextBlock _weekBarRight;

        // Card 2: Chats & auto-continue (mirrors TempTray GPU card)
        private TextBlock _selCountSub;
        private Border _autoMasterBtn;
        private Ellipse _autoMasterDot;
        private TextBlock _autoMasterText;
        private StackPanel _autoBodyPanel;
        private StackPanel _chatListPanel;
        private string _lastChatListKey;
        private Border _pillAutoAfterReset;
        private Border _pillOnlyLimit;
        private TextBox _msgBox;
        private TextBox _bufBox;
        private Button _modeUiBtn;
        private Button _modeCliBtn;
        private Button _sendNowBtn;
        private TextBlock _logLine;

        // Footer (100% identical structure to TempTray!)
        private Button _btnStacked;
        private Button _btnHoriz;
        private Button _btnCompact;
        private Button _btnIv1;
        private Button _btnIv2;
        private Button _btnIv5;
        private Button _btnStyle;
        private Button _btnAutostart;
        private Ellipse _autostartDot;
        private TextBlock _autostartLabel;
        private Button _btnExit;

        public event Action LayoutChanged;
        public event Action SettingsChanged;
        public event Action RefreshThreadsRequested;
        public event Action SelectCodexFolderRequested;
        public event Action ContinueNowRequested;
        public event Action SupportRequested;
        public event Action UpdateRequested;
        public event Action ColorDialogRequested;
        public event Action ExitRequested;

        public PopupWindow(AppConfig config, bool isLight)
        {
            _config = config;
            _isLight = isLight;
            _palette = Palette.Create(isLight);

            Title = "CodexTray — Limits Panel";
            Width = 368; // 344 card + 12*2 shadow margin (exact TempTray width!)
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.Manual;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            BuildUi();
        }

        public void SetTheme(bool isLight)
        {
            _isLight = isLight;
            _palette = Palette.Create(isLight);
            _lastChatListKey = null;
            BuildUi();
            UpdateSnapshot(_snapshot);
        }

        public void RebuildForLanguage()
        {
            _lastChatListKey = null;
            BuildUi();
            UpdateSnapshot(_snapshot);
        }

        public void SetUpdateAvailable(string tag, string url)
        {
            _updateTag = tag;
            if (_updateBtn != null)
            {
                if (!string.IsNullOrEmpty(tag))
                {
                    _isUpdating = false;
                    _updateBtn.IsEnabled = true;
                    _updateBtn.Content = "↑ Update";
                    SetTip(_updateBtn, Loc.T(
                        "Доступна новая версия " + tag + " — нажмите, чтобы скачать и установить автоматически",
                        "New version " + tag + " available — click to download and install automatically"));
                    _updateBtn.Visibility = Visibility.Visible;
                }
                else
                {
                    _updateBtn.Visibility = Visibility.Collapsed;
                }
            }
        }

        public void SetUpdateProgress(bool busy, string label)
        {
            _isUpdating = busy;
            if (_updateBtn != null)
            {
                _updateBtn.IsEnabled = !busy;
                if (!string.IsNullOrEmpty(label))
                    _updateBtn.Content = label;
                else if (!busy)
                    _updateBtn.Content = "↑ Update";
            }
        }

        private void SetTip(FrameworkElement el, string text)
        {
            if (el == null || string.IsNullOrEmpty(text)) return;
            ToolTipService.SetInitialShowDelay(el, 500);
            ToolTipService.SetBetweenShowDelay(el, 0);
            ToolTipService.SetShowDuration(el, 12000);
            ToolTipService.SetPlacement(el, PlacementMode.Top);
            ToolTipService.SetVerticalOffset(el, -4);
            el.ToolTip = new ToolTip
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
                    Padding = new Thickness(10, 6, 10, 6),
                    MaxWidth = 248,
                    Effect = new DropShadowEffect
                    {
                        BlurRadius = 12,
                        ShadowDepth = 2,
                        Opacity = _isLight ? 0.16 : 0.45,
                        Color = Colors.Black
                    },
                    Child = new TextBlock
                    {
                        Text = text,
                        TextWrapping = TextWrapping.Wrap,
                        FontFamily = Theme.UiFont,
                        FontSize = 10.6,
                        LineHeight = 14.5,
                        Foreground = Theme.FreezeBrush(_palette.ValueText)
                    }
                }
            };
        }

        public void SetLogLine(string msg)
        {
            _statusLogText = msg ?? "";
            if (_logLine != null) _logLine.Text = _statusLogText;
        }

        public void SetSendingState(bool sending)
        {
            _isSending = sending;
            if (_sendNowBtn != null)
            {
                _sendNowBtn.Content = sending
                    ? Loc.T("Отправляю…", "Sending…")
                    : Loc.T("▶  Продолжить", "▶  Continue now");
                _sendNowBtn.IsEnabled = !sending;
            }
        }

        private void BuildUi()
        {
            Grid outer = new Grid { Margin = new Thickness(12) };

            _rootBorder = new Border
            {
                Width = 344,
                CornerRadius = new CornerRadius(12),
                Background = Theme.FreezeBrush(_palette.PopupBg),
                BorderBrush = Theme.FreezeBrush(_palette.PopupBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 12, 14, 12),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 18,
                    ShadowDepth = 4,
                    Opacity = _isLight ? 0.22 : 0.55,
                    Color = Colors.Black
                }
            };

            StackPanel main = new StackPanel();

            // --- HEADER (exact TempTray layout) ---
            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock title = new TextBlock
            {
                Text = Loc.T("Лимиты Codex", "Codex Limits"),
                FontFamily = Theme.DisplayFont,
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.ValueText),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(title, 0);
            header.Children.Add(title);

            // Compact update pill
            _updateBtn = MakeSmallHeaderButton("↑ Update",
                _isLight ? Color.FromArgb(0x22, 0x02, 0x84, 0xC7) : Color.FromArgb(0x28, 0x38, 0xBD, 0xF8),
                _isLight ? Color.FromArgb(0x55, 0x02, 0x84, 0xC7) : Color.FromArgb(0x58, 0x38, 0xBD, 0xF8),
                _isLight ? Color.FromRgb(0x03, 0x69, 0xA1) : Color.FromRgb(0xE0, 0xF2, 0xFE));
            _updateBtn.Margin = new Thickness(6, 0, 5, 0);
            _updateBtn.Visibility = string.IsNullOrEmpty(_updateTag) ? Visibility.Collapsed : Visibility.Visible;
            if (!string.IsNullOrEmpty(_updateTag))
            {
                SetTip(_updateBtn, Loc.T(
                    "Доступна новая версия " + _updateTag + " — нажмите, чтобы скачать и установить автоматически",
                    "New version " + _updateTag + " available — click to download and install automatically"));
            }
            _updateBtn.Click += delegate
            {
                if (_isUpdating) return;
                if (UpdateRequested != null) UpdateRequested();
            };
            Grid.SetColumn(_updateBtn, 1);
            header.Children.Add(_updateBtn);

            // Heart button (exact TempTray!)
            Button heartBtn = MakeSmallHeaderButton("♥",
                _palette.ButtonBg, _palette.CardBorder, Color.FromRgb(0xF4, 0x72, 0xB6));
            heartBtn.FontSize = 11.5;
            heartBtn.Padding = new Thickness(7, 2, 7, 2);
            heartBtn.Margin = new Thickness(0, 0, 5, 0);
            SetTip(heartBtn, Loc.T("Поддержать разработку CodexTray (реквизиты кошельков)", "Support CodexTray development (crypto wallets)"));
            heartBtn.Click += delegate { if (SupportRequested != null) SupportRequested(); };
            Grid.SetColumn(heartBtn, 2);
            header.Children.Add(heartBtn);

            // Status pill (exact TempTray!)
            Border statusPill = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = Theme.FreezeBrush(_palette.ButtonBg),
                Padding = new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Center
            };
            SetTip(statusPill, Loc.T("Текущий статус отслеживания выбранных чатов Codex", "Current monitoring status for selected Codex chats"));
            StackPanel statusSp = new StackPanel { Orientation = Orientation.Horizontal };
            _statusDot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
            _statusBadgeText = new TextBlock
            {
                Text = "Live", FontFamily = Theme.UiFont, FontSize = 10.5,
                Foreground = Theme.FreezeBrush(_palette.MutedText), VerticalAlignment = VerticalAlignment.Center
            };
            statusSp.Children.Add(_statusDot);
            statusSp.Children.Add(_statusBadgeText);
            statusPill.Child = statusSp;
            Grid.SetColumn(statusPill, 3);
            header.Children.Add(statusPill);
            main.Children.Add(header);

            // --- CARD 1: LIMITS (mirrors TempTray CPU card!) ---
            Border limCard = BuildLimitsCard();
            limCard.Margin = new Thickness(0, 0, 0, 9);
            main.Children.Add(limCard);

            // --- CARD 2: CHATS & AUTO-CONTINUE (mirrors TempTray GPU card!) ---
            Border chatCard = BuildAutoContinueCard();
            chatCard.Margin = new Thickness(0, 0, 0, 10);
            main.Children.Add(chatCard);

            // --- FOOTER (100% identical to TempTray!) ---
            main.Children.Add(BuildFooter());

            _rootBorder.Child = main;
            outer.Children.Add(_rootBorder);
            Content = outer;
        }

        private Border BuildCardContainer()
        {
            return new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = Theme.FreezeBrush(_palette.CardBg),
                BorderBrush = Theme.FreezeBrush(_palette.CardBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10)
            };
        }

        private Border BuildLimitsCard()
        {
            Border card = BuildCardContainer();
            StackPanel sp = new StackPanel();

            // Top row: cyan icon + label/plan + big % / reset sub
            Grid top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            FrameworkElement icon = Theme.CreateCodexIcon(22, Color.FromRgb(0x38, 0xBD, 0xF8), Color.FromRgb(0x0F, 0x17, 0x2A));
            icon.Margin = new Thickness(0, 0, 10, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            top.Children.Add(icon);

            StackPanel nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            nameStack.Children.Add(new TextBlock
            {
                Text = Loc.T("5-ЧАСОВОЙ ЛИМИТ", "5-HOUR LIMIT"),
                FontFamily = Theme.UiFont, FontSize = 9.8, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.LabelText)
            });
            _planText = new TextBlock
            {
                Text = Loc.T("План Plus", "Plus plan"),
                FontFamily = Theme.UiFont, FontSize = 12.0, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.ValueText)
            };
            nameStack.Children.Add(_planText);
            Grid.SetColumn(nameStack, 1);
            top.Children.Add(nameStack);

            StackPanel pctStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            _pct5Big = new TextBlock
            {
                Text = "—%", FontFamily = Theme.DisplayFont, FontSize = 26, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, -4, 0, -2)
            };
            _resetSubText = new TextBlock
            {
                Text = Loc.T("сброс —", "reset —"), FontFamily = Theme.UiFont, FontSize = 9.8,
                Foreground = Theme.FreezeBrush(_palette.MutedText), HorizontalAlignment = HorizontalAlignment.Right
            };
            pctStack.Children.Add(_pct5Big);
            pctStack.Children.Add(_resetSubText);
            Grid.SetColumn(pctStack, 2);
            top.Children.Add(pctStack);
            sp.Children.Add(top);

            // Thin 4px progress bar (exact TempTray!)
            _bar5Track = new Border
            {
                Height = 4, CornerRadius = new CornerRadius(2),
                Background = Theme.FreezeBrush(_palette.BarTrack),
                Margin = new Thickness(0, 8, 0, 5), ClipToBounds = true
            };
            _bar5Fill = new Border
            {
                Height = 4, CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Left, Width = 0,
                Background = Theme.FreezeBrush(_palette.Accent)
            };
            _bar5Track.Child = _bar5Fill;
            sp.Children.Add(_bar5Track);

            // 3-column metrics row (exact TempTray!)
            Grid metrics = new Grid();
            metrics.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metrics.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metrics.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _mUsedText = MakeMetricText(Loc.T("Потрачено —%", "Used —%"));
            _mWeekText = MakeMetricText(Loc.T("Нед. —%", "Weekly —%"));
            _mWeekText.HorizontalAlignment = HorizontalAlignment.Center;
            _mWeekDateText = MakeMetricText("—");
            _mWeekDateText.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(_mUsedText, 0);
            Grid.SetColumn(_mWeekText, 1);
            Grid.SetColumn(_mWeekDateText, 2);
            metrics.Children.Add(_mUsedText);
            metrics.Children.Add(_mWeekText);
            metrics.Children.Add(_mWeekDateText);
            sp.Children.Add(metrics);

            // Single clean wide sparkline chart (Remaining 0-100%, TempTray styling)
            Border singleChart = MakeChartBox(Loc.T("ИСТОРИЯ ОСТАТКА", "REMAINING HISTORY"), "0–100%", out _remChart);
            singleChart.Margin = new Thickness(0, 7, 0, 0);
            sp.Children.Add(singleChart);

            // Subtle weekly bar row
            Grid wRow = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            wRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            wRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            wRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _weekBarLeft = MakeMetricText(Loc.T("Недельный", "Weekly"));
            _weekBarLeft.FontSize = 10.0;
            _weekBarLeft.Margin = new Thickness(0, 0, 8, 0);
            Grid.SetColumn(_weekBarLeft, 0);
            wRow.Children.Add(_weekBarLeft);

            _bar7Track = new Border
            {
                Height = 4, CornerRadius = new CornerRadius(2),
                Background = Theme.FreezeBrush(_palette.BarTrack),
                VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true
            };
            _bar7Fill = new Border
            {
                Height = 4, CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Left, Width = 0,
                Background = Theme.FreezeBrush(Color.FromRgb(0x38, 0xBD, 0xF8))
            };
            _bar7Track.Child = _bar7Fill;
            Grid.SetColumn(_bar7Track, 1);
            wRow.Children.Add(_bar7Track);

            _weekBarRight = MakeMetricText("");
            _weekBarRight.FontSize = 10.0;
            _weekBarRight.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(_weekBarRight, 2);
            wRow.Children.Add(_weekBarRight);
            sp.Children.Add(wRow);

            card.Child = sp;
            return card;
        }

        private Border MakeChartBox(string title, string rangeLabel, out SparklineGraph graph)
        {
            StackPanel box = new StackPanel();
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            hdr.Children.Add(new TextBlock
            {
                Text = title, FontFamily = Theme.UiFont, FontSize = 9.4, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.MutedText)
            });
            hdr.Children.Add(new TextBlock
            {
                Text = rangeLabel, FontFamily = Theme.UiFont, FontSize = 9.4,
                Foreground = Theme.FreezeBrush(_palette.MutedText), HorizontalAlignment = HorizontalAlignment.Right
            });
            box.Children.Add(hdr);

            Border wrap = new Border
            {
                Height = 44, CornerRadius = new CornerRadius(5),
                Background = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x0A, 0x00, 0x00, 0x00) : Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
                BorderBrush = Theme.FreezeBrush(_palette.CardBorder),
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };
            graph = new SparklineGraph();
            wrap.Child = graph;
            box.Children.Add(wrap);
            return new Border { Child = box };
        }

        private Border BuildAutoContinueCard()
        {
            Border card = BuildCardContainer();
            StackPanel sp = new StackPanel();

            // Top row matching TempTray GPU card
            Grid top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            FrameworkElement loopIcon = Theme.CreateInfinityDotIcon(22, Color.FromRgb(0x34, 0xD3, 0x99));
            loopIcon.Margin = new Thickness(0, 0, 10, 0);
            loopIcon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(loopIcon, 0);
            top.Children.Add(loopIcon);

            StackPanel nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            nameStack.Children.Add(new TextBlock
            {
                Text = Loc.T("АВТОПРОДОЛЖЕНИЕ", "AUTO-CONTINUE"),
                FontFamily = Theme.UiFont, FontSize = 9.8, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.LabelText)
            });
            _selCountSub = new TextBlock
            {
                Text = Loc.T("Выбрано чатов: 0", "Selected: 0"),
                FontFamily = Theme.UiFont, FontSize = 11.8, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.ValueText)
            };
            nameStack.Children.Add(_selCountSub);
            Grid.SetColumn(nameStack, 1);
            top.Children.Add(nameStack);

            StackPanel rightCtrl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Button refBtn = MakeSmallHeaderButton("↻", _palette.ButtonBg, _palette.CardBorder, _palette.ValueText);
            refBtn.FontSize = 11.5;
            refBtn.Padding = new Thickness(7, 1, 7, 2);
            refBtn.Margin = new Thickness(0, 0, 6, 0);
            SetTip(refBtn, Loc.T("Перечитать логи Codex и обновить список чатов", "Rescan Codex logs and refresh the chat list"));
            refBtn.Click += delegate { _lastChatListKey = null; if (RefreshThreadsRequested != null) RefreshThreadsRequested(); };
            rightCtrl.Children.Add(refBtn);

            _autoMasterBtn = new Border
            {
                CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 3, 10, 3),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel masterSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _autoMasterDot = new Ellipse { Width = 6.5, Height = 6.5, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            _autoMasterText = new TextBlock
            {
                Text = Loc.T("Вкл", "ON"),
                FontFamily = Theme.UiFont, FontSize = 10.8, FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            masterSp.Children.Add(_autoMasterDot);
            masterSp.Children.Add(_autoMasterText);
            _autoMasterBtn.Child = masterSp;
            _autoMasterBtn.MouseEnter += delegate
            {
                _autoMasterBtn.Background = Theme.FreezeBrush(_config.AutoEnabled
                    ? Color.FromArgb(0x38, 0x34, 0xD3, 0x99)
                    : _palette.ButtonHoverBg);
            };
            _autoMasterBtn.MouseLeave += delegate { UpdateMasterSwitchVisual(); };
            _autoMasterBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _config.AutoEnabled = !_config.AutoEnabled;
                _config.Save();
                UpdateSnapshot(_snapshot);
                if (SettingsChanged != null) SettingsChanged();
            };
            SetTip(_autoMasterBtn, Loc.T(
                "Включить или выключить всё автопродолжение. Проценты лимита (5ч / 7д) и график продолжат обновляться",
                "Turn all auto-continue features on or off. Rate-limit percentages (5h / 7d) and chart stay live"));
            rightCtrl.Children.Add(_autoMasterBtn);
            Grid.SetColumn(rightCtrl, 2);
            top.Children.Add(rightCtrl);
            sp.Children.Add(top);

            _autoBodyPanel = new StackPanel();
            sp.Children.Add(_autoBodyPanel);

            // Multi-chat compact tile list (matches TempTray core tiles!)
            _autoBodyPanel.Children.Add(new TextBlock
            {
                Text = Loc.T("ЧАТЫ", "CHATS"),
                FontFamily = Theme.UiFont, FontSize = 9.6, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.MutedText), Margin = new Thickness(0, 0, 0, 4)
            });

            ScrollViewer sv = new ScrollViewer
            {
                MaxHeight = 140,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(0, 0, 0, 8),
                Resources = BuildThinScrollbarResources()
            };
            _chatListPanel = new StackPanel();
            sv.Content = _chatListPanel;
            _autoBodyPanel.Children.Add(sv);

            // Two sleek compact toggle chips (mirrors TempTray aesthetic)
            UniformGrid toggleGrid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 7) };
            _pillAutoAfterReset = MakeToggleChip(Loc.T("Авто после сброса", "Auto after reset"), _config.AutoEnabled, delegate
            {
                _config.AutoEnabled = !_config.AutoEnabled;
                _config.Save();
                UpdateSnapshot(_snapshot);
                if (SettingsChanged != null) SettingsChanged();
            });
            _pillAutoAfterReset.Margin = new Thickness(0, 0, 3, 0);
            SetTip(_pillAutoAfterReset, Loc.T(
                "Автоматически отправлять текст в отмеченные чаты, когда сбросится 5-часовой лимит",
                "Automatically send your message to checked chats once the 5-hour limit resets"));

            _pillOnlyLimit = MakeToggleChip(Loc.T("Только при лимите", "Only on limit"), _config.OnlyOnLimit, delegate
            {
                _config.OnlyOnLimit = !_config.OnlyOnLimit;
                _config.Save();
                UpdateToggleHighlights();
                if (SettingsChanged != null) SettingsChanged();
            });
            _pillOnlyLimit.Margin = new Thickness(3, 0, 0, 0);
            SetTip(_pillOnlyLimit, Loc.T(
                "Писать только в те чаты, которые реально остановились из-за 5ч лимита (завершённые чаты не трогает)",
                "Only message chats that actually stopped on a 5h usage limit (skips finished chats)"));
            toggleGrid.Children.Add(_pillAutoAfterReset);
            toggleGrid.Children.Add(_pillOnlyLimit);
            _autoBodyPanel.Children.Add(toggleGrid);

            // Text + Delay single compact row
            Grid msgRow = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            msgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            msgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            msgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            msgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });

            msgRow.Children.Add(new TextBlock
            {
                Text = Loc.T("Текст:", "Text:"), FontFamily = Theme.UiFont, FontSize = 10.5,
                Foreground = Theme.FreezeBrush(_palette.MutedText), VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            });
            _msgBox = MakeTextBox(_config.Message);
            _msgBox.LostFocus += delegate { SaveInputs(); };
            Border msgWrap = WrapInput(_msgBox);
            msgWrap.Margin = new Thickness(0, 0, 8, 0);
            SetTip(msgWrap, Loc.T("Текст, который виджет отправит в чат (например, «продолжай»)", "Message text sent to each selected chat (for example, \"continue\")"));
            Grid.SetColumn(msgWrap, 1);
            msgRow.Children.Add(msgWrap);

            TextBlock dLbl = new TextBlock
            {
                Text = Loc.T("Задержка:", "Delay:"), FontFamily = Theme.UiFont, FontSize = 10.5,
                Foreground = Theme.FreezeBrush(_palette.MutedText), VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };
            SetTip(dLbl, Loc.T("Сколько секунд подождать после времени сброса перед отправкой (от 5 до 600 с)", "Seconds to wait after the reset timestamp before sending (5–600 s)"));
            Grid.SetColumn(dLbl, 2);
            msgRow.Children.Add(dLbl);

            _bufBox = MakeTextBox(_config.BufferSec.ToString());
            _bufBox.TextAlignment = TextAlignment.Center;
            _bufBox.LostFocus += delegate { SaveInputs(); };
            Border bufWrap = WrapInput(_bufBox);
            SetTip(bufWrap, Loc.T("Запас в секундах после сброса, чтобы лимит точно обновился на сервере", "Extra buffer in seconds after reset so the limit is definitely cleared"));
            Grid.SetColumn(bufWrap, 3);
            msgRow.Children.Add(bufWrap);
            _autoBodyPanel.Children.Add(msgRow);

            // Mode segment + Continue now button (TempTray crisp flat style!)
            Grid actRow = new Grid();
            actRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.92, GridUnitType.Star) });
            actRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            actRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.18, GridUnitType.Star) });

            Border modeTrack = MakeSegmentTrack();
            UniformGrid modeGrp = new UniformGrid { Columns = 2 };
            _modeUiBtn = MakeSegmentButton(Loc.T("Скрытно", "Stealth"), 10.6, new Thickness(2, 0, 2, 0));
            _modeUiBtn.Height = 22;
            SetTip(_modeUiBtn, Loc.T(
                "Скрытно открывает чат в Codex, сам находит поле ввода, отправляет текст, возвращает мышку и сворачивает окно",
                "Stealthily opens the chat in Codex, auto-detects the input box, sends the message, restores cursor & minimizes Codex back"));
            _modeUiBtn.Click += delegate { _config.SendMethod = "ui"; _config.Save(); UpdateToggleHighlights(); };
            _modeCliBtn = MakeSegmentButton("CLI", 10.6, new Thickness(2, 0, 2, 0));
            _modeCliBtn.Height = 22;
            _modeCliBtn.Margin = new Thickness(2, 0, 0, 0);
            SetTip(_modeCliBtn, Loc.T(
                "Отправляет сообщение в очередь через встроенный codex.exe без показа окна (работает не со всеми открытыми чатами Desktop)",
                "Queues the message via bundled codex.exe without showing the window (some Desktop-owned threads may stay paused)"));
            _modeCliBtn.Click += delegate { _config.SendMethod = "cli"; _config.Save(); UpdateToggleHighlights(); };
            modeGrp.Children.Add(_modeUiBtn);
            modeGrp.Children.Add(_modeCliBtn);
            modeTrack.Child = modeGrp;
            Grid.SetColumn(modeTrack, 0);
            actRow.Children.Add(modeTrack);

            _sendNowBtn = MakeActionButton(Loc.T("▶  Продолжить", "▶  Continue now"), false);
            _sendNowBtn.Height = 30;
            _sendNowBtn.Background = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x20, 0x02, 0x84, 0xC7) : Color.FromArgb(0x28, 0x38, 0xBD, 0xF8));
            _sendNowBtn.BorderBrush = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x55, 0x02, 0x84, 0xC7) : Color.FromArgb(0x58, 0x38, 0xBD, 0xF8));
            _sendNowBtn.Foreground = Theme.FreezeBrush(_isLight ? Color.FromRgb(0x03, 0x69, 0xA1) : Color.FromRgb(0xE0, 0xF2, 0xFE));
            SetTip(_sendNowBtn, Loc.T("Не ждать сброса и прямо сейчас отправить сообщение во все отмеченные чаты", "Send your message to all checked chats immediately without waiting for reset"));
            _sendNowBtn.Click += delegate { SaveInputs(); if (ContinueNowRequested != null) ContinueNowRequested(); };
            Grid.SetColumn(_sendNowBtn, 2);
            actRow.Children.Add(_sendNowBtn);
            _autoBodyPanel.Children.Add(actRow);

            _logLine = new TextBlock
            {
                Text = string.IsNullOrEmpty(_statusLogText)
                    ? Loc.T("Автоопределение поля · готов", "Auto-detect active · ready")
                    : _statusLogText,
                FontFamily = Theme.UiFont, FontSize = 9.8,
                Foreground = Theme.FreezeBrush(_palette.MutedText),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(1, 6, 1, 0)
            };
            sp.Children.Add(_logLine);

            card.Child = sp;
            return card;
        }

        private UIElement BuildFooter()
        {
            StackPanel sp = new StackPanel();

            // Row 1: exact TempTray edge-to-edge layout + interval segments
            Grid r1 = new Grid();
            r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.55, GridUnitType.Star) });
            r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            Border layoutTrack = MakeSegmentTrack();
            UniformGrid layoutGroup = new UniformGrid { Columns = 3, Rows = 1 };
            _btnStacked = MakeSegmentButton(Loc.T("2 стр.", "2 rows"), 11.0, new Thickness(4, 0, 4, 0));
            SetTip(_btnStacked, Loc.T("Вид плашки: 5ч и 7д лимит в две строки", "Pill layout: 5h and 7d limits stacked in two rows"));
            _btnStacked.Click += delegate { _config.SetLayoutMode(WidgetLayoutMode.Stacked); _config.Save(); UpdateToggleHighlights(); if (LayoutChanged != null) LayoutChanged(); };
            _btnHoriz = MakeSegmentButton(Loc.T("1 стр.", "1 row"), 11.0, new Thickness(4, 0, 4, 0));
            _btnHoriz.Margin = new Thickness(2, 0, 2, 0);
            SetTip(_btnHoriz, Loc.T("Вид плашки: остаток 5ч и время сброса в одну строку", "Pill layout: 5h remaining and reset time in one row"));
            _btnHoriz.Click += delegate { _config.SetLayoutMode(WidgetLayoutMode.Horizontal); _config.Save(); UpdateToggleHighlights(); if (LayoutChanged != null) LayoutChanged(); };
            _btnCompact = MakeSegmentButton(Loc.T("Комп.", "Mini"), 11.0, new Thickness(4, 0, 4, 0));
            SetTip(_btnCompact, Loc.T("Компактная плашка: процент 5ч и время сброса", "Compact pill: 5h percent and reset time"));
            _btnCompact.Click += delegate { _config.SetLayoutMode(WidgetLayoutMode.Compact); _config.Save(); UpdateToggleHighlights(); if (LayoutChanged != null) LayoutChanged(); };
            layoutGroup.Children.Add(_btnStacked);
            layoutGroup.Children.Add(_btnHoriz);
            layoutGroup.Children.Add(_btnCompact);
            layoutTrack.Child = layoutGroup;
            Grid.SetColumn(layoutTrack, 0);
            r1.Children.Add(layoutTrack);

            string sUnit = Loc.T("с", "s");
            Border ivTrack = MakeSegmentTrack();
            UniformGrid ivGroup = new UniformGrid { Columns = 3, Rows = 1 };
            _btnIv1 = MakeSegmentButton("1" + sUnit, 11.0, new Thickness(2, 0, 2, 0));
            SetTip(_btnIv1, Loc.T("Проверять логи Codex каждую секунду", "Check Codex logs every 1 second"));
            _btnIv1.Click += delegate { _config.IntervalMs = 1000; _config.Save(); UpdateToggleHighlights(); };
            _btnIv2 = MakeSegmentButton("2" + sUnit, 11.0, new Thickness(2, 0, 2, 0));
            _btnIv2.Margin = new Thickness(2, 0, 2, 0);
            SetTip(_btnIv2, Loc.T("Проверять логи Codex каждые 2 секунды (рекомендуется)", "Check Codex logs every 2 seconds (recommended)"));
            _btnIv2.Click += delegate { _config.IntervalMs = 2000; _config.Save(); UpdateToggleHighlights(); };
            _btnIv5 = MakeSegmentButton("5" + sUnit, 11.0, new Thickness(2, 0, 2, 0));
            SetTip(_btnIv5, Loc.T("Проверять логи Codex каждые 5 секунд (минимум нагрузки)", "Check Codex logs every 5 seconds (lowest overhead)"));
            _btnIv5.Click += delegate { _config.IntervalMs = 5000; _config.Save(); UpdateToggleHighlights(); };
            ivGroup.Children.Add(_btnIv1);
            ivGroup.Children.Add(_btnIv2);
            ivGroup.Children.Add(_btnIv5);
            ivTrack.Child = ivGroup;
            Grid.SetColumn(ivTrack, 2);
            r1.Children.Add(ivTrack);
            sp.Children.Add(r1);

            // Row 2: exact TempTray 3-button row (Style | Autostart | Exit)
            Grid r2 = new Grid { Margin = new Thickness(0, 7, 0, 0) };
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.12, GridUnitType.Star) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.22, GridUnitType.Star) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.76, GridUnitType.Star) });

            _btnStyle = MakeActionButton(Loc.T("🎨  Фон", "🎨  Style"), false);
            SetTip(_btnStyle, Loc.T("Настроить фон, цвет, прозрачность и тонкую рамку плашки", "Customize pill background, color, opacity and border"));
            _btnStyle.Click += delegate { if (ColorDialogRequested != null) ColorDialogRequested(); };
            Grid.SetColumn(_btnStyle, 0);
            r2.Children.Add(_btnStyle);

            _btnAutostart = MakeActionButton("", false);
            StackPanel autoSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            _autostartDot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            _autostartLabel = new TextBlock { Text = Loc.T("Автозапуск", "Autostart"), FontFamily = Theme.UiFont, FontSize = 11.0, VerticalAlignment = VerticalAlignment.Center };
            autoSp.Children.Add(_autostartDot);
            autoSp.Children.Add(_autostartLabel);
            _btnAutostart.Content = autoSp;
            SetTip(_btnAutostart, Loc.T("Включить или выключить автозапуск CodexTray вместе с Windows", "Toggle launching CodexTray automatically with Windows"));
            _btnAutostart.Click += delegate { Interop.SetAutostart(!Interop.IsAutostartEnabled()); UpdateToggleHighlights(); if (SettingsChanged != null) SettingsChanged(); };
            Grid.SetColumn(_btnAutostart, 2);
            r2.Children.Add(_btnAutostart);

            _btnExit = MakeActionButton(Loc.T("Выход", "Exit"), true);
            SetTip(_btnExit, Loc.T("Закрыть виджет CodexTray", "Close CodexTray widget"));
            _btnExit.Click += delegate { if (ExitRequested != null) ExitRequested(); };
            Grid.SetColumn(_btnExit, 4);
            r2.Children.Add(_btnExit);
            sp.Children.Add(r2);

            UpdateToggleHighlights();
            return sp;
        }

        private ResourceDictionary BuildThinScrollbarResources()
        {
            string trackHex = _isLight ? "#10000000" : "#14FFFFFF";
            string thumbHex = _isLight ? "#44000000" : "#4DFFFFFF";
            string hoverHex = _isLight ? "#66000000" : "#78FFFFFF";
            string xaml =
                "<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "<Style TargetType='{x:Type ScrollBar}'>" +
                "<Setter Property='Width' Value='5'/>" +
                "<Setter Property='MinWidth' Value='5'/>" +
                "<Setter Property='Margin' Value='4,0,1,0'/>" +
                "<Setter Property='Background' Value='Transparent'/>" +
                "<Setter Property='Template'><Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type ScrollBar}'>" +
                "<Grid Background='Transparent'>" +
                "<Border Width='3' HorizontalAlignment='Center' CornerRadius='1.5' Background='" + trackHex + "'/>" +
                "<Track x:Name='PART_Track' IsDirectionReversed='true'>" +
                "<Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Focusable='False' Opacity='0'/></Track.DecreaseRepeatButton>" +
                "<Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Focusable='False' Opacity='0'/></Track.IncreaseRepeatButton>" +
                "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'>" +
                "<Border x:Name='tb' CornerRadius='2.5' Background='" + thumbHex + "'/>" +
                "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='tb' Property='Background' Value='" + hoverHex + "'/>" +
                "</Trigger></ControlTemplate.Triggers>" +
                "</ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                "</Track></Grid></ControlTemplate></Setter.Value></Setter></Style></ResourceDictionary>";
            return (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        private TextBlock MakeMetricText(string text)
        {
            return new TextBlock
            {
                Text = text, FontFamily = Theme.UiFont, FontSize = 10.2,
                Foreground = Theme.FreezeBrush(_palette.LabelText)
            };
        }

        private Border MakeToggleChip(string text, bool active, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 4, 8, 4),
                Cursor = Cursors.Hand
            };
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(new Ellipse { Width = 5.5, Height = 5.5, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(new TextBlock { Text = text, FontFamily = Theme.UiFont, FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center });
            b.Child = sp;
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (onClick != null) onClick(); };
            UpdateChipVisual(b, active);
            return b;
        }

        private void UpdateChipVisual(Border b, bool on)
        {
            if (b == null) return;
            b.Background = Theme.FreezeBrush(on ? Color.FromArgb(0x22, 0x34, 0xD3, 0x99) : _palette.CardAltBg);
            b.BorderBrush = Theme.FreezeBrush(on ? Color.FromArgb(0x55, 0x34, 0xD3, 0x99) : _palette.CardBorder);
            StackPanel sp = b.Child as StackPanel;
            if (sp != null && sp.Children.Count >= 2)
            {
                ((Ellipse)sp.Children[0]).Fill = Theme.FreezeBrush(on ? Color.FromRgb(0x34, 0xD3, 0x99) : _palette.MutedText);
                ((TextBlock)sp.Children[1]).Foreground = Theme.FreezeBrush(on ? _palette.ValueText : _palette.MutedText);
            }
        }

        private Border MakeSegmentTrack()
        {
            return new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(3),
                BorderThickness = new Thickness(1),
                Background = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x0D, 0x00, 0x00, 0x00) : Color.FromRgb(0x13, 0x15, 0x1B)),
                BorderBrush = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x14, 0x00, 0x00, 0x00) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF))
            };
        }

        private Button MakeSegmentButton(string text, double fontSize, Thickness padding)
        {
            Button btn = new Button
            {
                Content = text, FontFamily = Theme.UiFont, FontSize = fontSize,
                Padding = padding, BorderThickness = new Thickness(1),
                Background = Theme.FreezeBrush(Color.FromArgb(0x01, 0x00, 0x00, 0x00)), BorderBrush = Brushes.Transparent,
                Foreground = Theme.FreezeBrush(_palette.MutedText),
                Cursor = Cursors.Hand, Height = 26,
                HorizontalAlignment = HorizontalAlignment.Stretch, Tag = "off"
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(5.5));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            MultiTrigger hov = new MultiTrigger();
            hov.Conditions.Add(new Condition { Property = Button.IsMouseOverProperty, Value = true });
            hov.Conditions.Add(new Condition { Property = Button.TagProperty, Value = "off" });
            hov.Setters.Add(new Setter(Border.BackgroundProperty, Theme.FreezeBrush(_isLight ? Color.FromArgb(0x0E, 0x00, 0x00, 0x00) : Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)), "bd"));
            tpl.Triggers.Add(hov);
            btn.Template = tpl;
            return btn;
        }

        private Button MakeSmallHeaderButton(string text, Color bg, Color border, Color fg)
        {
            Button btn = new Button
            {
                Content = text, FontFamily = Theme.UiFont, FontSize = 10.0, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(fg), Background = Theme.FreezeBrush(bg),
                BorderBrush = Theme.FreezeBrush(border), BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 2, 7, 2), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            Trigger h = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
            h.Setters.Add(new Setter(Border.BackgroundProperty, Theme.FreezeBrush(_palette.ButtonHoverBg), "bd"));
            tpl.Triggers.Add(h);
            btn.Template = tpl;
            return btn;
        }

        private Button MakeActionButton(string text, bool isDangerHover)
        {
            Button btn = new Button
            {
                Content = text, FontFamily = Theme.UiFont, FontSize = 11.0, FontWeight = FontWeights.Medium,
                Foreground = Theme.FreezeBrush(_isLight ? Color.FromRgb(0x37, 0x41, 0x51) : Color.FromRgb(0xD8, 0xDC, 0xE4)),
                Background = Theme.FreezeBrush(_isLight ? Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF) : Color.FromRgb(0x23, 0x26, 0x2E)),
                BorderBrush = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x1A, 0x00, 0x00, 0x00) : Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1), Padding = new Thickness(6, 0, 6, 0),
                Height = 32, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Stretch
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            Trigger h = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
            h.Setters.Add(new Setter(Border.BackgroundProperty,
                Theme.FreezeBrush(isDangerHover
                    ? Color.FromArgb(0x36, 0xEF, 0x44, 0x44)
                    : _palette.ButtonHoverBg), "bd"));
            tpl.Triggers.Add(h);
            btn.Template = tpl;
            return btn;
        }

        private TextBox MakeTextBox(string val)
        {
            return new TextBox
            {
                Text = val ?? "", FontFamily = Theme.UiFont, FontSize = 11.0,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Foreground = Theme.FreezeBrush(_palette.ValueText),
                CaretBrush = Theme.FreezeBrush(_palette.Accent),
                VerticalContentAlignment = VerticalAlignment.Center
            };
        }

        private Border WrapInput(TextBox tb)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = Theme.FreezeBrush(_palette.InputBg),
                BorderBrush = Theme.FreezeBrush(_palette.CardBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 3, 7, 3),
                Child = tb
            };
        }

        public void FlushPendingInputs()
        {
            SaveInputs();
        }

        private void SaveInputs()
        {
            if (_msgBox != null && _msgBox.Text.Trim().Length > 0)
                _config.Message = _msgBox.Text.Trim();
            if (_bufBox != null)
            {
                int b;
                if (int.TryParse(_bufBox.Text.Trim(), out b))
                    _config.BufferSec = Math.Max(5, Math.Min(600, b));
                _bufBox.Text = _config.BufferSec.ToString();
            }
            _config.Save();
        }

        private void SetSegActive(Button b, bool active)
        {
            if (b == null) return;
            b.Tag = active ? "on" : "off";
            b.Background = Theme.FreezeBrush(active
                ? (_isLight ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x28, 0x2C, 0x36))
                : Color.FromArgb(0x01, 0x00, 0x00, 0x00));
            b.BorderBrush = Theme.FreezeBrush(active ? _palette.CardBorder : Colors.Transparent);
            b.Foreground = Theme.FreezeBrush(active ? _palette.ValueText : _palette.MutedText);
            b.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
        }

        private void UpdateMasterSwitchVisual()
        {
            if (_autoMasterBtn == null) return;
            bool on = _config.AutoEnabled;
            _autoMasterBtn.Background = Theme.FreezeBrush(on
                ? Color.FromArgb(0x26, 0x34, 0xD3, 0x99)
                : _palette.ButtonBg);
            _autoMasterBtn.BorderBrush = Theme.FreezeBrush(on
                ? Color.FromArgb(0x5A, 0x34, 0xD3, 0x99)
                : _palette.CardBorder);
            if (_autoMasterDot != null)
                _autoMasterDot.Fill = Theme.FreezeBrush(on ? Color.FromRgb(0x34, 0xD3, 0x99) : _palette.MutedText);
            if (_autoMasterText != null)
            {
                _autoMasterText.Text = on ? Loc.T("Вкл", "ON") : Loc.T("Выкл", "OFF");
                _autoMasterText.Foreground = Theme.FreezeBrush(on ? _palette.ValueText : _palette.MutedText);
            }
            if (_autoBodyPanel != null)
                _autoBodyPanel.Opacity = on ? 1.0 : 0.45;
        }

        private void UpdateToggleHighlights()
        {
            WidgetLayoutMode mode = _config.GetLayoutMode();
            SetSegActive(_btnStacked, mode == WidgetLayoutMode.Stacked);
            SetSegActive(_btnHoriz, mode == WidgetLayoutMode.Horizontal);
            SetSegActive(_btnCompact, mode == WidgetLayoutMode.Compact);

            SetSegActive(_btnIv1, _config.IntervalMs <= 1200);
            SetSegActive(_btnIv2, _config.IntervalMs > 1200 && _config.IntervalMs <= 3000);
            SetSegActive(_btnIv5, _config.IntervalMs > 3000);

            SetSegActive(_modeUiBtn, _config.SendMethod != "cli");
            SetSegActive(_modeCliBtn, _config.SendMethod == "cli");

            UpdateChipVisual(_pillAutoAfterReset, _config.AutoEnabled);
            UpdateChipVisual(_pillOnlyLimit, _config.OnlyOnLimit);
            UpdateMasterSwitchVisual();

            if (_logLine != null && string.IsNullOrEmpty(_statusLogText))
            {
                _logLine.Text = _config.AutoEnabled
                    ? Loc.T("Автоопределение поля · готов", "Auto-detect active · ready")
                    : Loc.T("Автопродолжение выключено · проценты обновляются", "Auto-continue off · limits stay live");
            }

            bool autoOn = Interop.IsAutostartEnabled();
            if (_btnAutostart != null)
            {
                _btnAutostart.Background = Theme.FreezeBrush(autoOn ? Color.FromArgb(0x26, 0x34, 0xD3, 0x99) : (_isLight ? Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF) : Color.FromRgb(0x23, 0x26, 0x2E)));
                _btnAutostart.BorderBrush = Theme.FreezeBrush(autoOn ? Color.FromArgb(0x55, 0x34, 0xD3, 0x99) : _palette.CardBorder);
            }
            if (_autostartDot != null)
                _autostartDot.Fill = Theme.FreezeBrush(autoOn ? Color.FromRgb(0x34, 0xD3, 0x99) : _palette.MutedText);
            if (_autostartLabel != null)
                _autostartLabel.Foreground = Theme.FreezeBrush(autoOn ? _palette.ValueText : _palette.MutedText);
        }

        public void UpdateSnapshot(CodexSnapshot snap)
        {
            _snapshot = snap ?? new CodexSnapshot();
            long now = CodexMonitor.NowEpoch();

            // Status pill
            if (!_snapshot.HasRateLimits && _snapshot.Threads.Count == 0)
            {
                _statusDot.Fill = Theme.FreezeBrush(_palette.MutedText);
                _statusBadgeText.Text = Loc.T("Нет логов", "No logs");
            }
            else if (!_snapshot.HasRateLimits)
            {
                _statusDot.Fill = Theme.FreezeBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
                _statusBadgeText.Text = Loc.T("Ожидание", "Waiting");
            }
            else if (!_config.AutoEnabled)
            {
                _statusDot.Fill = Theme.FreezeBrush(_palette.MutedText);
                _statusBadgeText.Text = Loc.T("Авто выкл", "Auto off");
            }
            else if (_snapshot.WeeklyBlocked)
            {
                _statusDot.Fill = Theme.FreezeBrush(Color.FromRgb(0xEF, 0x44, 0x44));
                _statusBadgeText.Text = Loc.T("Нед. лимит", "Weekly cap");
            }
            else if (_snapshot.AnySelectedLimit5h)
            {
                _statusDot.Fill = Theme.FreezeBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
                _statusBadgeText.Text = Loc.T("Жду сброса", "Waiting");
            }
            else if (_snapshot.AnySelectedWorking)
            {
                _statusDot.Fill = Theme.FreezeBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
                _statusBadgeText.Text = Loc.T("Работает", "Working");
            }
            else
            {
                _statusDot.Fill = Theme.FreezeBrush(Color.FromRgb(0x34, 0xD3, 0x99));
                _statusBadgeText.Text = "Codex • Live";
            }

            if (string.IsNullOrEmpty(_snapshot.PlanType) && !_snapshot.HasRateLimits)
            {
                _planText.Text = Loc.T("Нет данных", "No data");
            }
            else
            {
                string plan = string.IsNullOrEmpty(_snapshot.PlanType) ? "Plus" :
                    (char.ToUpper(_snapshot.PlanType[0]) + _snapshot.PlanType.Substring(1));
                _planText.Text = Loc.T("План " + plan, plan + " plan");
            }

            double rem5 = _snapshot.Remaining5hPct;
            double used5 = Math.Max(0, 100.0 - rem5);
            Color qCol = _snapshot.HasRateLimits ? Theme.GetQuotaColor(rem5, _isLight) : _palette.MutedText;
            _pct5Big.Text = _snapshot.HasRateLimits ? (Math.Round(rem5).ToString("0") + "%") : "—%";
            _pct5Big.Foreground = Theme.FreezeBrush(_snapshot.HasRateLimits ? qCol : _palette.MutedText);

            if (_snapshot.EffectiveResetEpoch.HasValue)
            {
                long ep = _snapshot.EffectiveResetEpoch.Value;
                DateTime dt = CodexMonitor.EpochToLocal(ep);
                long sendAt = ep + _config.BufferSec;
                if (now < ep)
                    _resetSubText.Text = Loc.T("↻ " + dt.ToString("HH:mm") + " · " + Theme.FormatCompactCountdown(ep - now),
                                               "↻ " + dt.ToString("HH:mm") + " · " + Theme.FormatCompactCountdown(ep - now));
                else if (now < sendAt)
                    _resetSubText.Text = Loc.T("пауза " + (sendAt - now) + "с", "buffer " + (sendAt - now) + "s");
                else
                    _resetSubText.Text = Loc.T("сбросилось " + dt.ToString("HH:mm"), "reset " + dt.ToString("HH:mm"));
            }
            else
            {
                _resetSubText.Text = "—";
            }

            double trackW5 = _bar5Track.ActualWidth > 10 ? _bar5Track.ActualWidth : 294;
            _bar5Fill.Width = _snapshot.HasRateLimits ? Math.Max(0, trackW5 * (rem5 / 100.0)) : 0;
            _bar5Fill.Background = Theme.FreezeBrush(qCol);

            double rem7 = _snapshot.RemainingWeeklyPct;
            _mUsedText.Text = _snapshot.HasRateLimits
                ? Loc.T(string.Format("Расход {0:0}%", used5), string.Format("Used {0:0}%", used5))
                : Loc.T("Расход —%", "Used —%");
            _mWeekText.Text = _snapshot.HasRateLimits
                ? Loc.T(string.Format("Нед. {0:0}%", rem7), string.Format("7d {0:0}%", rem7))
                : Loc.T("Нед. —%", "7d —%");
            _mWeekDateText.Text = _snapshot.ResetWeeklyEpoch.HasValue
                ? Loc.T("до " + CodexMonitor.EpochToLocal(_snapshot.ResetWeeklyEpoch.Value).ToString("dd.MM"),
                        CodexMonitor.EpochToLocal(_snapshot.ResetWeeklyEpoch.Value).ToString("MM/dd"))
                : "—";

            _remChart.Update(_snapshot.Remaining5hHistory, qCol, _palette.ChartGrid, _config.HistorySize);

            double trackW7 = _bar7Track.ActualWidth > 10 ? _bar7Track.ActualWidth : 150;
            _bar7Fill.Width = _snapshot.HasRateLimits ? Math.Max(0, trackW7 * (rem7 / 100.0)) : 0;
            _bar7Fill.Background = Theme.FreezeBrush(Theme.GetWeeklyColor(rem7, _isLight));
            _weekBarLeft.Text = _snapshot.HasRateLimits
                ? Loc.T(string.Format("Недельный {0:0}%", rem7), string.Format("Weekly {0:0}%", rem7))
                : Loc.T("Недельный —", "Weekly —");
            _weekBarRight.Text = _snapshot.ResetWeeklyEpoch.HasValue
                ? CodexMonitor.EpochToLocal(_snapshot.ResetWeeklyEpoch.Value).ToString(Loc.IsRu ? "dd.MM HH:mm" : "MM/dd HH:mm")
                : "";

            // Multi-chat list
            System.Text.StringBuilder keySb = new System.Text.StringBuilder();
            keySb.Append(Loc.IsRu ? "R|" : "E|").Append(_snapshot.EmptyReason ?? "").Append('|').Append(_snapshot.ActiveCodexHome ?? "").Append('|');
            HashSet<string> sel = new HashSet<string>(_config.SelectedThreadIds ?? new List<string>());
            for (int i = 0; i < _snapshot.Threads.Count; i++)
            {
                ThreadInfo ti = _snapshot.Threads[i];
                keySb.Append(ti.Id).Append(':').Append((int)ti.State).Append(':').Append(sel.Contains(ti.Id) ? '1' : '0').Append('|');
            }
            string listKey = keySb.ToString();
            if (listKey != _lastChatListKey)
            {
                _lastChatListKey = listKey;
                RebuildChatList(_snapshot.Threads, sel, now);
            }
            _selCountSub.Text = Loc.T("Выбрано чатов: " + sel.Count, "Selected: " + sel.Count);
            UpdateToggleHighlights();
        }

        private void RebuildChatList(List<ThreadInfo> threads, HashSet<string> sel, long now)
        {
            _chatListPanel.Children.Clear();
            if (threads.Count == 0)
            {
                StackPanel emptySp = new StackPanel { Margin = new Thickness(4, 6, 4, 6) };
                string reasonText;
                if (_snapshot.EmptyReason == "no_folder")
                    reasonText = Loc.T(
                        "Папка .codex не найдена. Если Codex стоит в другой папке (например, на диске E:), укажите её ниже.",
                        "Codex data folder not found. If Codex is stored elsewhere (e.g. drive E:), pick it below.");
                else if (_snapshot.EmptyReason == "no_sessions")
                    reasonText = Loc.T(
                        "Папка найдена, но чатов пока нет. Отправьте сообщение в Codex Desktop.",
                        "Folder found, but no chats yet. Send a message in Codex Desktop.");
                else
                    reasonText = Loc.T("Чаты Codex не найдены", "No Codex chats found");

                emptySp.Children.Add(new TextBlock
                {
                    Text = reasonText,
                    FontFamily = Theme.UiFont, FontSize = 10.4,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Theme.FreezeBrush(_palette.MutedText),
                    Margin = new Thickness(0, 0, 0, 8)
                });
                Button pickBtn = MakeActionButton(Loc.T("Выбрать папку Codex…", "Choose Codex folder…"), false);
                pickBtn.Height = 28;
                pickBtn.FontSize = 10.6;
                pickBtn.Click += delegate { if (SelectCodexFolderRequested != null) SelectCodexFolderRequested(); };
                emptySp.Children.Add(pickBtn);
                _chatListPanel.Children.Add(emptySp);
                return;
            }

            for (int i = 0; i < threads.Count; i++)
            {
                ThreadInfo ti = threads[i];
                bool isSel = sel.Contains(ti.Id);
                string tid = ti.Id;

                Color dotCol, subCol;
                string stText;
                if (ti.State == ThreadStateKind.Working)
                { dotCol = Color.FromRgb(0x38, 0xBD, 0xF8); subCol = dotCol; stText = Loc.T("работает", "working"); }
                else if (ti.State == ThreadStateKind.OldLimit)
                { dotCol = _palette.MutedText; subCol = _palette.MutedText; stText = Loc.T("старый лимит", "old limit"); }
                else if (ti.State == ThreadStateKind.LongLimit)
                { dotCol = Color.FromRgb(0xEF, 0x44, 0x44); subCol = dotCol; stText = Loc.T("недельный лимит", "weekly limit"); }
                else if (ti.State == ThreadStateKind.Limit5h)
                { dotCol = Color.FromRgb(0xFB, 0xBF, 0x24); subCol = dotCol; stText = Loc.T("ждёт сброса 5ч", "waiting 5h"); }
                else if (ti.State == ThreadStateKind.Completed)
                { dotCol = Color.FromRgb(0x34, 0xD3, 0x99); subCol = _palette.MutedText; stText = Loc.T("завершён", "done"); }
                else if (ti.State == ThreadStateKind.Aborted)
                { dotCol = _palette.MutedText; subCol = _palette.MutedText; stText = Loc.T("остановлен", "stopped"); }
                else
                { dotCol = _palette.MutedText; subCol = _palette.MutedText; stText = Loc.T("ожидание", "idle"); }

                Border row = new Border
                {
                    Height = 44,
                    CornerRadius = new CornerRadius(6),
                    Background = Theme.FreezeBrush(isSel ? _palette.CardSelectedBg : _palette.CardAltBg),
                    BorderBrush = Theme.FreezeBrush(isSel ? Color.FromArgb(0x66, 0x38, 0xBD, 0xF8) : _palette.CardBorder),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(8, 0, 5, 0),
                    Margin = new Thickness(0, 0, 0, i == threads.Count - 1 ? 0 : 4),
                    Cursor = Cursors.Hand
                };
                Grid g = new Grid { VerticalAlignment = VerticalAlignment.Center };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Border chk = new Border
                {
                    Width = 15, Height = 15, CornerRadius = new CornerRadius(4),
                    Background = Theme.FreezeBrush(isSel ? Color.FromRgb(0x38, 0xBD, 0xF8) : Colors.Transparent),
                    BorderBrush = Theme.FreezeBrush(isSel ? Color.FromRgb(0x38, 0xBD, 0xF8) : _palette.MutedText),
                    BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 7, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                chk.Child = new TextBlock
                {
                    Text = isSel ? "✓" : "", FontFamily = Theme.UiFont, FontSize = 10.0, FontWeight = FontWeights.Bold,
                    Foreground = Theme.FreezeBrush(Color.FromRgb(0x0F, 0x17, 0x2A)),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, -1, 0, 0)
                };
                Grid.SetColumn(chk, 0); g.Children.Add(chk);

                Ellipse dot = new Ellipse { Width = 6, Height = 6, Fill = Theme.FreezeBrush(dotCol), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(dot, 1); g.Children.Add(dot);

                StackPanel textSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                textSp.Children.Add(new TextBlock
                {
                    Text = ti.Title,
                    FontFamily = Theme.UiFont,
                    FontSize = 11.4,
                    FontWeight = FontWeights.Medium,
                    Foreground = Theme.FreezeBrush(_palette.ValueText),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                string pfx = string.IsNullOrEmpty(ti.Project) ? "" : (ti.Project + " · ");
                textSp.Children.Add(new TextBlock
                {
                    Text = pfx + stText,
                    FontFamily = Theme.UiFont,
                    FontSize = 10.2,
                    Foreground = Theme.FreezeBrush(subCol),
                    Margin = new Thickness(0, 1, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                Grid.SetColumn(textSp, 2); g.Children.Add(textSp);

                Brush arrowRest = Theme.FreezeBrush(_palette.LabelText);
                Brush arrowHover = Theme.FreezeBrush(_palette.Accent);
                Canvas iconC = new Canvas { Width = 16, Height = 16 };
                Path extBox = new Path
                {
                    Data = Geometry.Parse("M 6.8,3.2 L 4.0,3.2 C 3.0,3.2 2.2,4.0 2.2,5.0 L 2.2,12.0 C 2.2,13.0 3.0,13.8 4.0,13.8 L 11.0,13.8 C 12.0,13.8 12.8,13.0 12.8,12.0 L 12.8,9.2"),
                    Stroke = arrowRest,
                    StrokeThickness = 1.45,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round
                };
                Path extArrow = new Path
                {
                    Data = Geometry.Parse("M 9.2,2.4 L 13.6,2.4 L 13.6,6.8 M 13.4,2.6 L 7.4,8.6"),
                    Stroke = arrowRest,
                    StrokeThickness = 1.45,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round
                };
                iconC.Children.Add(extBox);
                iconC.Children.Add(extArrow);
                Viewbox extVb = new Viewbox { Width = 12.5, Height = 12.5, Stretch = Stretch.Uniform, Child = iconC };
                Border openBtn = new Border
                {
                    Width = 24, Height = 24,
                    CornerRadius = new CornerRadius(6),
                    Background = Theme.FreezeBrush(Color.FromArgb(0x01, 0x00, 0x00, 0x00)),
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(4, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = extVb
                };
                openBtn.MouseEnter += delegate
                {
                    openBtn.Background = Theme.FreezeBrush(_palette.ButtonHoverBg);
                    openBtn.BorderBrush = Theme.FreezeBrush(_palette.CardBorder);
                    extBox.Stroke = arrowHover;
                    extArrow.Stroke = arrowHover;
                };
                openBtn.MouseLeave += delegate
                {
                    openBtn.Background = Theme.FreezeBrush(Color.FromArgb(0x01, 0x00, 0x00, 0x00));
                    openBtn.BorderBrush = Brushes.Transparent;
                    extBox.Stroke = arrowRest;
                    extArrow.Stroke = arrowRest;
                };
                SetTip(openBtn, Loc.T("Открыть этот чат в Codex Desktop", "Open this chat in Codex Desktop"));
                openBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                openBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; CodexMonitor.OpenThreadDeepLink(tid); };
                Grid.SetColumn(openBtn, 3); g.Children.Add(openBtn);

                row.Child = g;
                row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    if (_config.SelectedThreadIds == null) _config.SelectedThreadIds = new List<string>();
                    if (_config.SelectedThreadIds.Contains(tid)) _config.SelectedThreadIds.Remove(tid);
                    else _config.SelectedThreadIds.Add(tid);
                    _config.Save();
                    _lastChatListKey = null;
                    UpdateSnapshot(_snapshot);
                };
                _chatListPanel.Children.Add(row);
            }
        }

        // --- SUPPORT / CRYPTO WALLETS DIALOG (identical to TempTray) ---
        public static void ShowSupportDialog(bool isLight)
        {
            Window dlg = new Window
            {
                Title = Loc.T("Поддержать CodexTray", "Support CodexTray"),
                Width = 486, SizeToContent = SizeToContent.Height,
                WindowStyle = WindowStyle.None, AllowsTransparency = true,
                Background = Brushes.Transparent,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize, Topmost = true
            };
            dlg.Content = BuildSupportDialogContent(isLight, delegate { dlg.Close(); });
            dlg.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) dlg.Close(); };
            dlg.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed) { try { dlg.DragMove(); } catch { } }
            };
            dlg.ShowDialog();
        }

        public static UIElement BuildSupportDialogContent(bool isLight, Action onClose)
        {
            Palette pal = Palette.Create(isLight);
            Border outer = new Border
            {
                Margin = new Thickness(12), CornerRadius = new CornerRadius(12),
                Background = Theme.FreezeBrush(pal.PopupBg),
                BorderBrush = Theme.FreezeBrush(pal.PopupBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(18, 15, 14, 15),
                Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = isLight ? 0.22 : 0.55, Color = Colors.Black }
            };
            StackPanel root = new StackPanel();
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 4, 3) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock title = new TextBlock { FontFamily = Theme.DisplayFont, FontSize = 15.0, FontWeight = FontWeights.SemiBold, Foreground = Theme.FreezeBrush(pal.ValueText), VerticalAlignment = VerticalAlignment.Center };
            title.Inlines.Add(new Run("♥  ") { Foreground = Theme.FreezeBrush(Color.FromRgb(0xF4, 0x72, 0xB6)) });
            title.Inlines.Add(new Run(Loc.T("Поддержать проект", "Support project")));
            Grid.SetColumn(title, 0); hdr.Children.Add(title);

            Border closeBtn = MakeWalletBtn("✕", pal, false, new Thickness(8, 3, 8, 3), delegate { if (onClose != null) onClose(); });
            Grid.SetColumn(closeBtn, 1); hdr.Children.Add(closeBtn);
            root.Children.Add(hdr);

            root.Children.Add(new TextBlock
            {
                Text = Loc.T("Если CodexTray оказался полезен — спасибо за поддержку разработки!", "If you find CodexTray useful, thanks for supporting development!"),
                FontFamily = Theme.UiFont, FontSize = 11.2, TextWrapping = TextWrapping.Wrap,
                Foreground = Theme.FreezeBrush(pal.MutedText), Margin = new Thickness(0, 0, 4, 10)
            });

            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 600, Padding = new Thickness(0, 0, 4, 0) };
            StackPanel list = new StackPanel();
            list.Children.Add(BuildWalletGroup("Bitcoin (BTC)", Color.FromRgb(0xF7, 0x93, 0x1A), new string[] {
                "bc1qmgm8kumzesyp3uvzs00x2l7dkx37gxncxg6aeq",
                "bc1quz3akscxttvq22u3kg60hqcq4d6up99j3r2s2j"
            }, pal));
            list.Children.Add(BuildWalletGroup("Ethereum (ETH)", Color.FromRgb(0x62, 0x7E, 0xEA), new string[] {
                "0xD944B27A340786b107B3190E6A5C6232fE4fdF1D",
                "0xfE0A8163Eb49a7d173b3C9C5bC46e28B3A95aF58"
            }, pal));
            list.Children.Add(BuildWalletGroup("GRAM (TON)", Color.FromRgb(0x38, 0xBD, 0xF8), new string[] {
                "UQDz4pObm1jmI5KPgOYDckno1jt5KH4X50wHNiEKCtPIB8iW",
                "UQDTC2KAZc65Nm2P_50RQ7AYHvhWAYZ6tjaFlkzUyJ0YIFW-",
                "UQCGVX9IpbBsunHZoy0jlcliB4MZd9_8XCiLGa70vJIsxxRk"
            }, pal));
            list.Children.Add(BuildWalletGroup("Solana (SOL)", Color.FromRgb(0x99, 0x45, 0xFF), new string[] {
                "7ng6DzVquxZdhx4zDfDAM17EwQbH6FEYV8YopbLHUuEz",
                "CZvKBoecfKfULZP3Bi7s8B7hdTtxUyQ77qWkBhhJJhHh"
            }, pal));
            list.Children.Add(BuildWalletGroup("Tron (TRC-20)", Color.FromRgb(0x26, 0xA1, 0x7B), new string[] {
                "TDuMsoWon25xuW3RCWiJfFkGNfSap4nHaZ",
                "TTcnfCQeyjVe27YAEVwDWAVAtaYjSAssbw"
            }, pal));
            sv.Content = list;
            root.Children.Add(sv);
            outer.Child = root;
            return outer;
        }

        private static Border BuildWalletGroup(string network, Color accent, string[] addresses, Palette pal)
        {
            Border card = new Border { CornerRadius = new CornerRadius(8), Background = Theme.FreezeBrush(pal.CardBg), BorderBrush = Theme.FreezeBrush(pal.CardBorder), BorderThickness = new Thickness(1), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 7) };
            StackPanel sp = new StackPanel();
            StackPanel netRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
            netRow.Children.Add(new Ellipse { Width = 6.5, Height = 6.5, Fill = Theme.FreezeBrush(accent), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            netRow.Children.Add(new TextBlock { Text = network, FontFamily = Theme.UiFont, FontSize = 11.2, FontWeight = FontWeights.SemiBold, Foreground = Theme.FreezeBrush(pal.ValueText) });
            sp.Children.Add(netRow);
            for (int i = 0; i < addresses.Length; i++)
            {
                string addr = addresses[i];
                Grid r = new Grid { Margin = new Thickness(0, i == 0 ? 0 : 4, 0, 0) };
                r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
                r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                r.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                TextBlock num = new TextBlock { Text = (i + 1) + ".", FontFamily = Theme.UiFont, FontSize = 10.5, Foreground = Theme.FreezeBrush(pal.MutedText), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(num, 0); r.Children.Add(num);
                TextBlock a = new TextBlock { Text = addr, FontFamily = Theme.MonoFont, FontSize = 9.9, Foreground = Theme.FreezeBrush(pal.ValueText), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) };
                Grid.SetColumn(a, 1); r.Children.Add(a);
                TextBlock lbl = new TextBlock { Text = Loc.T("Копировать", "Copy"), FontFamily = Theme.UiFont, FontSize = 10.2, Foreground = Theme.FreezeBrush(pal.ValueText) };
                Border btn = new Border { CornerRadius = new CornerRadius(6), Background = Theme.FreezeBrush(pal.ButtonBg), BorderBrush = Theme.FreezeBrush(pal.CardBorder), BorderThickness = new Thickness(1), Padding = new Thickness(9, 3, 9, 3), Child = lbl, Cursor = Cursors.Hand };
                btn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    Interop.SetClipboardText(addr);
                    lbl.Text = Loc.T("Готово ✓", "Copied ✓");
                    lbl.Foreground = Theme.FreezeBrush(Color.FromRgb(0x34, 0xD3, 0x99));
                };
                Grid.SetColumn(btn, 2); r.Children.Add(btn);
                sp.Children.Add(r);
            }
            card.Child = sp;
            return card;
        }

        private static Border MakeWalletBtn(string text, Palette pal, bool accent, Thickness pad, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = Theme.FreezeBrush(accent ? pal.Accent : pal.ButtonBg),
                BorderBrush = Theme.FreezeBrush(accent ? pal.Accent : pal.CardBorder),
                BorderThickness = new Thickness(1),
                Padding = pad, Cursor = Cursors.Hand,
                Child = new TextBlock { Text = text, FontFamily = Theme.UiFont, FontSize = 10.5, FontWeight = accent ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Theme.FreezeBrush(accent ? Color.FromRgb(0x0F, 0x17, 0x2A) : pal.ValueText) }
            };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (onClick != null) onClick(); };
            return b;
        }

        // --- PILL STYLE / COLOR DIALOG (TempTray exact visual twin!) ---
        public static void ShowPillStyleDialog(AppConfig cfg, CodexSnapshot snap, bool isLight, Action onLivePreview)
        {
            Palette pal = Palette.Create(isLight);
            string origStyle = cfg.GetEffectivePillStyle();
            string origColor = cfg.PillCustomColor ?? "#1A1C22";
            int origOpacity = cfg.PillCustomOpacity;
            bool origBorder = cfg.PillShowBorder;

            string curStyle = origStyle;
            string curColor = origColor;
            int curOpacity = origOpacity;
            bool curBorder = origBorder;

            Window dlg = new Window
            {
                Title = Loc.T("Фон виджета", "Widget background"),
                Width = 408, SizeToContent = SizeToContent.Height,
                WindowStyle = WindowStyle.None, AllowsTransparency = true,
                Background = Brushes.Transparent,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize, Topmost = true,
                UseLayoutRounding = true, SnapsToDevicePixels = true
            };

            Border outer = new Border
            {
                Margin = new Thickness(14), CornerRadius = new CornerRadius(12),
                Background = Theme.FreezeBrush(pal.PopupBg),
                BorderBrush = Theme.FreezeBrush(pal.PopupBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(18, 15, 18, 16),
                Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Opacity = isLight ? 0.24 : 0.60, Color = Colors.Black }
            };
            StackPanel sp = new StackPanel();

            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            hdr.Children.Add(new TextBlock { Text = Loc.T("Фон виджета", "Widget background"), FontFamily = Theme.DisplayFont, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Theme.FreezeBrush(pal.ValueText), VerticalAlignment = VerticalAlignment.Center });
            Border xBtn = MakeWalletBtn("✕", pal, false, new Thickness(8, 3, 8, 3), delegate { dlg.Tag = "cancel"; dlg.Close(); });
            xBtn.HorizontalAlignment = HorizontalAlignment.Right;
            hdr.Children.Add(xBtn);
            sp.Children.Add(hdr);

            Border strip = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = Theme.FreezeBrush(isLight ? Color.FromRgb(0xE8, 0xEC, 0xF3) : Color.FromRgb(0x0E, 0x10, 0x15)),
                BorderBrush = Theme.FreezeBrush(pal.CardBorder), BorderThickness = new Thickness(1),
                Height = 68, Margin = new Thickness(0, 0, 0, 12)
            };
            Grid prevHost = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Border prevPill = new Border { CornerRadius = new CornerRadius(8), Height = 36, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = prevHost };
            strip.Child = prevPill;
            sp.Children.Add(strip);

            string[] ids = { "transparent", "subtle", "dark", "light", "custom" };
            string[] names = { Loc.T("Прозр.", "Clear"), Loc.T("Стекло", "Glass"), Loc.T("Тёмн.", "Dark"), Loc.T("Светл.", "Light"), Loc.T("Свой", "Custom") };
            Border presetWrap = new Border { CornerRadius = new CornerRadius(8), Background = Theme.FreezeBrush(isLight ? Color.FromArgb(0x0D, 0x00, 0x00, 0x00) : Color.FromRgb(0x13, 0x15, 0x1B)), BorderBrush = Theme.FreezeBrush(pal.CardBorder), BorderThickness = new Thickness(1), Padding = new Thickness(2), Margin = new Thickness(0, 0, 0, 12) };
            UniformGrid presetGrid = new UniformGrid { Columns = 5 };
            Border[] presetBtns = new Border[ids.Length];
            presetWrap.Child = presetGrid;
            sp.Children.Add(presetWrap);

            Grid colHdr = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            colHdr.Children.Add(new TextBlock { Text = Loc.T("ЦВЕТ", "COLOR"), FontFamily = Theme.UiFont, FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = Theme.FreezeBrush(pal.MutedText), VerticalAlignment = VerticalAlignment.Center });
            Border hexBadge = new Border { CornerRadius = new CornerRadius(99), Background = Theme.FreezeBrush(pal.CardBg), BorderBrush = Theme.FreezeBrush(pal.CardBorder), BorderThickness = new Thickness(1), Padding = new Thickness(7, 2, 9, 2), HorizontalAlignment = HorizontalAlignment.Right };
            StackPanel hexSp = new StackPanel { Orientation = Orientation.Horizontal };
            Border hexDot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            TextBlock hexTxt = new TextBlock { Text = curColor, FontFamily = Theme.MonoFont, FontSize = 10.2, Foreground = Theme.FreezeBrush(pal.ValueText), VerticalAlignment = VerticalAlignment.Center };
            hexSp.Children.Add(hexDot); hexSp.Children.Add(hexTxt); hexBadge.Child = hexSp; colHdr.Children.Add(hexBadge);
            sp.Children.Add(colHdr);

            string[] swatches = { "#0E1015", "#1F222C", "#334155", "#1D4ED8", "#0D9488", "#7C3AED", "#BE123C", "#F1F5F9" };
            UniformGrid swGrid = new UniformGrid { Columns = 8, Margin = new Thickness(0, 0, 0, 14) };
            Border[] swRings = new Border[swatches.Length];
            for (int i = 0; i < swatches.Length; i++)
            {
                Color sc; AppConfig.TryParseHexRgb(swatches[i], out sc);
                Border innerSw = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(7), Background = Theme.FreezeBrush(sc), BorderBrush = Theme.FreezeBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1) };
                Border ring = new Border { Padding = new Thickness(2), CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Center, Cursor = Cursors.Hand, Child = innerSw };
                swRings[i] = ring; swGrid.Children.Add(ring);
            }
            sp.Children.Add(swGrid);

            Grid opHdr = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            opHdr.Children.Add(new TextBlock { Text = Loc.T("Непрозрачность", "Opacity"), FontFamily = Theme.UiFont, FontSize = 11, Foreground = Theme.FreezeBrush(pal.MutedText) });
            TextBlock opVal = new TextBlock { Text = curOpacity + "%", FontFamily = Theme.UiFont, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Theme.FreezeBrush(pal.ValueText), HorizontalAlignment = HorizontalAlignment.Right };
            opHdr.Children.Add(opVal); sp.Children.Add(opHdr);

            Border slTrack = new Border { Height = 20, Background = Theme.FreezeBrush(Color.FromArgb(0x01, 0x00, 0x00, 0x00)), Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 12) };
            Grid slGrid = new Grid();
            Border slBgBar = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Theme.FreezeBrush(pal.BarTrack), VerticalAlignment = VerticalAlignment.Center };
            Border slFillBar = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Theme.FreezeBrush(pal.Accent), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            Ellipse slThumb = new Ellipse { Width = 14, Height = 14, Fill = Brushes.White, Stroke = Theme.FreezeBrush(pal.Accent), StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            slGrid.Children.Add(slBgBar); slGrid.Children.Add(slFillBar); slGrid.Children.Add(slThumb); slTrack.Child = slGrid;
            sp.Children.Add(slTrack);

            Grid bdRow = new Grid { Margin = new Thickness(0, 0, 0, 15), Cursor = Cursors.Hand, Background = Theme.FreezeBrush(Color.FromArgb(0x01, 0x00, 0x00, 0x00)) };
            bdRow.Children.Add(new TextBlock { Text = Loc.T("Тонкая рамка", "Thin border"), FontFamily = Theme.UiFont, FontSize = 11.4, Foreground = Theme.FreezeBrush(pal.ValueText), VerticalAlignment = VerticalAlignment.Center });
            Border swTrack = new Border { Width = 38, Height = 20, CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(2) };
            Ellipse swKnob = new Ellipse { Width = 16, Height = 16, Fill = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            swTrack.Child = swKnob; bdRow.Children.Add(swTrack);
            sp.Children.Add(bdRow);

            Action refreshVisuals = delegate
            {
                cfg.PillStyle = curStyle; cfg.PillCustomColor = curColor; cfg.PillCustomOpacity = curOpacity; cfg.PillShowBorder = curBorder;
                for (int i = 0; i < ids.Length; i++)
                {
                    bool act = ids[i] == curStyle;
                    presetBtns[i].Background = Theme.FreezeBrush(act ? (isLight ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x28, 0x2C, 0x36)) : Color.FromArgb(0x01, 0x00, 0x00, 0x00));
                    TextBlock tb = presetBtns[i].Child as TextBlock;
                    if (tb != null) { tb.Foreground = Theme.FreezeBrush(act ? pal.ValueText : pal.MutedText); tb.FontWeight = act ? FontWeights.SemiBold : FontWeights.Normal; }
                }
                Color hexC; AppConfig.TryParseHexRgb(curColor, out hexC);
                hexDot.Background = Theme.FreezeBrush(hexC); hexTxt.Text = curColor.ToUpperInvariant();
                for (int i = 0; i < swatches.Length; i++)
                    swRings[i].BorderBrush = Theme.FreezeBrush((string.Equals(swatches[i], curColor, StringComparison.OrdinalIgnoreCase) && curStyle == "custom") ? pal.Accent : Colors.Transparent);

                opVal.Text = curOpacity + "%";
                double totalW = slGrid.ActualWidth > 20 ? slGrid.ActualWidth : 344;
                double frac = Math.Max(0, Math.Min(1.0, curOpacity / 100.0));
                slFillBar.Width = totalW * frac;
                slThumb.Margin = new Thickness(Math.Max(0, Math.Min(totalW - 14, totalW * frac - 7)), 0, 0, 0);
                swTrack.Background = Theme.FreezeBrush(curBorder ? pal.Accent : pal.BarTrack);
                swKnob.HorizontalAlignment = curBorder ? HorizontalAlignment.Right : HorizontalAlignment.Left;

                Color pbg = Colors.Transparent, pbd = Colors.Transparent;
                if (curStyle == "subtle") { pbg = isLight ? Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF); pbd = isLight ? Color.FromArgb(0x20, 0x00, 0x00, 0x00) : Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF); }
                else if (curStyle == "dark") { pbg = Color.FromArgb(0xD8, 0x16, 0x18, 0x20); pbd = Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF); }
                else if (curStyle == "light") { pbg = Color.FromArgb(0xE8, 0xF8, 0xFA, 0xFC); pbd = Color.FromArgb(0x2A, 0x00, 0x00, 0x00); }
                else if (curStyle == "custom") { byte a = (byte)Math.Max(0, Math.Min(255, (curOpacity * 255) / 100)); pbg = Color.FromArgb(a, hexC.R, hexC.G, hexC.B); pbd = Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF); }
                bool sb = curBorder && curStyle != "transparent";
                prevPill.Background = Theme.FreezeBrush(pbg);
                prevPill.BorderBrush = Theme.FreezeBrush(sb ? pbd : Colors.Transparent);
                prevPill.BorderThickness = new Thickness(sb ? 1 : 0);
                WidgetWindow.PopulateContent(prevHost, snap ?? new CodexSnapshot(), cfg, pal);
                if (onLivePreview != null) onLivePreview();
            };

            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                Border pb = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(4, 5, 4, 5), Background = Theme.FreezeBrush(Color.FromArgb(0x01, 0x00, 0x00, 0x00)), Cursor = Cursors.Hand, Child = new TextBlock { Text = names[i], FontFamily = Theme.UiFont, FontSize = 10.2, HorizontalAlignment = HorizontalAlignment.Center } };
                pb.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                pb.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; curStyle = id; if (id == "custom" && curOpacity < 10) curOpacity = 70; refreshVisuals(); };
                presetBtns[i] = pb; presetGrid.Children.Add(pb);
            }
            for (int i = 0; i < swatches.Length; i++)
            {
                string hex = swatches[i];
                swRings[i].MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                swRings[i].MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; curColor = hex; curStyle = "custom"; if (curOpacity < 10) curOpacity = 70; refreshVisuals(); };
            }

            bool dragging = false;
            Action<MouseEventArgs> moveSl = delegate(MouseEventArgs e)
            {
                double w = slGrid.ActualWidth > 20 ? slGrid.ActualWidth : 344;
                int pct = (int)Math.Round(Math.Max(0, Math.Min(1.0, e.GetPosition(slGrid).X / w)) * 100);
                if (pct != curOpacity || curStyle != "custom") { curOpacity = pct; curStyle = "custom"; refreshVisuals(); }
            };
            slTrack.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; dragging = true; slTrack.CaptureMouse(); moveSl(e); };
            slTrack.MouseMove += delegate(object s, MouseEventArgs e) { if (dragging) moveSl(e); };
            slTrack.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { if (dragging) { dragging = false; slTrack.ReleaseMouseCapture(); moveSl(e); } };
            bdRow.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            bdRow.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; curBorder = !curBorder; refreshVisuals(); };

            UniformGrid btnRow = new UniformGrid { Columns = 2 };
            Border cancelBtn = MakeWalletBtn(Loc.T("Отмена", "Cancel"), pal, false, new Thickness(0, 7, 0, 7), delegate { dlg.Tag = "cancel"; dlg.Close(); });
            ((TextBlock)cancelBtn.Child).HorizontalAlignment = HorizontalAlignment.Center; cancelBtn.Margin = new Thickness(0, 0, 6, 0);
            Border saveBtn = MakeWalletBtn(Loc.T("Сохранить", "Save"), pal, true, new Thickness(0, 7, 0, 7), delegate { dlg.Tag = "save"; dlg.Close(); });
            ((TextBlock)saveBtn.Child).HorizontalAlignment = HorizontalAlignment.Center; saveBtn.Margin = new Thickness(6, 0, 0, 0);
            btnRow.Children.Add(cancelBtn); btnRow.Children.Add(saveBtn); sp.Children.Add(btnRow);

            outer.Child = sp; dlg.Content = outer;
            dlg.Loaded += delegate { refreshVisuals(); };
            dlg.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { dlg.Tag = "cancel"; dlg.Close(); } };
            dlg.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed && !dragging) { try { dlg.DragMove(); } catch { } } };
            dlg.ShowDialog();

            if (Convert.ToString(dlg.Tag) == "save") cfg.Save();
            else { cfg.PillStyle = origStyle; cfg.PillCustomColor = origColor; cfg.PillCustomOpacity = origOpacity; cfg.PillShowBorder = origBorder; if (onLivePreview != null) onLivePreview(); }
        }
    }
}
