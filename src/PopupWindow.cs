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
        private string _updateUrl;
        private string _statusLogText = "";
        private bool _isSending;
        private bool _isCalibrating;

        private Border _outerBorder;
        private StackPanel _root;
        private Border _updateBtn;
        private TextBlock _updateText;
        private TextBlock _badgeText;
        private Ellipse _badgeDot;
        private TextBlock _pct5Big;
        private Border _bar5Fill;
        private Border _bar5Track;
        private TextBlock _resetLine;
        private TextBlock _planLine;
        private SparklineGraph _spark5;
        private TextBlock _weeklyPctText;
        private Border _bar7Fill;
        private Border _bar7Track;
        private TextBlock _weeklyResetText;
        private TextBlock _selCountText;
        private StackPanel _chatListPanel;
        private string _lastChatListKey;

        private TextBox _msgBox;
        private TextBox _bufBox;
        private Border _sendNowBtn;
        private TextBlock _sendNowText;
        private TextBlock _calInfoText;
        private Border _calBtn;
        private TextBlock _calBtnText;
        private TextBlock _logLine;

        private Border _autoToggle;
        private Border _onlyLimitToggle;
        private Border _modeUiPill;
        private Border _modeCliPill;
        private Border _layoutStackedPill;
        private Border _layoutHorizPill;
        private Border _layoutCompactPill;
        private Border _autostartBtn;
        private Ellipse _autostartDot;
        private TextBlock _autostartText;

        public event Action LayoutChanged;
        public event Action SettingsChanged;
        public event Action LanguageChanged;
        public event Action RefreshThreadsRequested;
        public event Action ContinueNowRequested;
        public event Action CalibrateRequested;
        public event Action TestPointRequested;
        public event Action SupportRequested;
        public event Action ColorDialogRequested;
        public event Action ExitRequested;

        public PopupWindow(AppConfig config, bool isLight)
        {
            _config = config;
            _isLight = isLight;
            _palette = Palette.Create(isLight);

            Title = "CodexTray Panel";
            Width = 420;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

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
            _updateUrl = url;
            if (_updateBtn != null)
            {
                _updateBtn.Visibility = string.IsNullOrEmpty(tag) ? Visibility.Collapsed : Visibility.Visible;
                if (_updateText != null && !string.IsNullOrEmpty(tag))
                    _updateText.Text = "↑ " + tag;
            }
        }

        public void SetLogLine(string msg)
        {
            _statusLogText = msg ?? "";
            if (_logLine != null) _logLine.Text = _statusLogText;
        }

        public void SetSendingState(bool sending)
        {
            _isSending = sending;
            if (_sendNowText != null)
                _sendNowText.Text = sending
                    ? Loc.T("Отправляю…", "Sending…")
                    : Loc.T("Продолжить выбранные сейчас", "Continue selected now");
            if (_sendNowBtn != null) _sendNowBtn.Opacity = sending ? 0.7 : 1.0;
        }

        public void SetCalibratingState(bool calibrating)
        {
            _isCalibrating = calibrating;
            if (_calBtnText != null)
                _calBtnText.Text = calibrating
                    ? Loc.T("Кликни в поле…", "Click box…")
                    : Loc.T("🎯 Указать поле", "🎯 Pick box");
            UpdateCalibrationLabel();
        }

        private void BuildUi()
        {
            _outerBorder = new Border
            {
                Margin = new Thickness(10),
                CornerRadius = new CornerRadius(14),
                Background = Theme.FreezeBrush(_palette.PopupBg),
                BorderBrush = Theme.FreezeBrush(_palette.PopupBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 12, 14, 12),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 22,
                    ShadowDepth = 4,
                    Opacity = _isLight ? 0.22 : 0.60,
                    Color = Colors.Black
                }
            };

            _root = new StackPanel();
            _outerBorder.Child = _root;
            Content = _outerBorder;

            // --- HEADER ---
            Grid hdr = new Grid { Margin = new Thickness(2, 0, 2, 10) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            FrameworkElement logo = Theme.CreateCodexIcon(20, _palette.Accent, Colors.White);
            logo.Margin = new Thickness(0, 0, 8, 0);
            titleRow.Children.Add(logo);
            titleRow.Children.Add(new TextBlock
            {
                Text = "CodexTray",
                FontFamily = Theme.DisplayFont,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.ValueText),
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(titleRow, 0);
            hdr.Children.Add(titleRow);

            StackPanel rightHdr = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _updateText = new TextBlock
            {
                Text = string.IsNullOrEmpty(_updateTag) ? "" : ("↑ " + _updateTag),
                FontFamily = Theme.UiFont,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0x34, 0xD3, 0x99))
            };
            _updateBtn = MakePillButton(_updateText, Color.FromArgb(0x28, 0x34, 0xD3, 0x99), Color.FromArgb(0x55, 0x34, 0xD3, 0x99), new Thickness(7, 3, 7, 3), delegate
            {
                try
                {
                    Process.Start(new ProcessStartInfo(string.IsNullOrEmpty(_updateUrl) ? UpdateChecker.LatestReleasePageUrl : _updateUrl) { UseShellExecute = true });
                }
                catch { }
            });
            _updateBtn.Margin = new Thickness(0, 0, 5, 0);
            _updateBtn.Visibility = string.IsNullOrEmpty(_updateTag) ? Visibility.Collapsed : Visibility.Visible;
            rightHdr.Children.Add(_updateBtn);

            TextBlock langTxt = new TextBlock
            {
                Text = Loc.IsRu ? "RU" : "EN",
                FontFamily = Theme.UiFont, FontSize = 10.3, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.ValueText)
            };
            Border langBtn = MakePillButton(langTxt, _palette.ButtonBg, _palette.CardBorder, new Thickness(7, 3, 7, 3), delegate
            {
                string next = Loc.IsRu ? "en" : "ru";
                _config.Language = next;
                Loc.SetLanguage(next);
                _config.Save();
                if (LanguageChanged != null) LanguageChanged();
            });
            langBtn.Margin = new Thickness(0, 0, 5, 0);
            langBtn.ToolTip = Loc.T("Переключить язык (RU / EN)", "Switch language (RU / EN)");
            rightHdr.Children.Add(langBtn);

            TextBlock heartTxt = new TextBlock
            {
                Text = "♥", FontFamily = Theme.UiFont, FontSize = 11.5,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xF4, 0x72, 0xB6))
            };
            Border heartBtn = MakePillButton(heartTxt, Color.FromArgb(0x20, 0xF4, 0x72, 0xB6), Color.FromArgb(0x38, 0xF4, 0x72, 0xB6), new Thickness(7, 2, 7, 2), delegate
            {
                if (SupportRequested != null) SupportRequested();
            });
            heartBtn.Margin = new Thickness(0, 0, 6, 0);
            heartBtn.ToolTip = Loc.T("Поддержать проект", "Support project");
            rightHdr.Children.Add(heartBtn);

            Border badge = new Border
            {
                CornerRadius = new CornerRadius(99),
                Background = Theme.FreezeBrush(_palette.CardBg),
                BorderBrush = Theme.FreezeBrush(_palette.CardBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 3, 8, 3)
            };
            StackPanel bsp = new StackPanel { Orientation = Orientation.Horizontal };
            _badgeDot = new Ellipse { Width = 6.5, Height = 6.5, Fill = Theme.FreezeBrush(_palette.MutedText), Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
            _badgeText = new TextBlock { Text = "Live", FontFamily = Theme.UiFont, FontSize = 10.5, FontWeight = FontWeights.Medium, Foreground = Theme.FreezeBrush(_palette.ValueText) };
            bsp.Children.Add(_badgeDot);
            bsp.Children.Add(_badgeText);
            badge.Child = bsp;
            rightHdr.Children.Add(badge);

            Grid.SetColumn(rightHdr, 2);
            hdr.Children.Add(rightHdr);
            _root.Children.Add(hdr);

            // --- CARD 1: LIMITS + SPARKLINE ---
            Border limCard = MakeCard(new Thickness(13, 11, 13, 10), new Thickness(0, 0, 0, 9));
            StackPanel limSp = new StackPanel();

            Grid lTop = new Grid();
            lTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            lTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel lMeta = new StackPanel();
            lMeta.Children.Add(new TextBlock
            {
                Text = Loc.T("5-ЧАСОВОЙ ЛИМИТ", "5-HOUR LIMIT"),
                FontFamily = Theme.UiFont, FontSize = 9.5, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.LabelText)
            });
            _planLine = new TextBlock
            {
                Text = Loc.T("План Plus", "Plus plan"),
                FontFamily = Theme.DisplayFont, FontSize = 12.2, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.ValueText), Margin = new Thickness(0, 1, 0, 0)
            };
            lMeta.Children.Add(_planLine);
            Grid.SetColumn(lMeta, 0);
            lTop.Children.Add(lMeta);

            _pct5Big = new TextBlock
            {
                Text = "—%",
                FontFamily = Theme.DisplayFont, FontSize = 27, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.ValueText), VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_pct5Big, 1);
            lTop.Children.Add(_pct5Big);
            limSp.Children.Add(lTop);

            _bar5Track = new Border
            {
                Height = 6, CornerRadius = new CornerRadius(3),
                Background = Theme.FreezeBrush(_palette.BarTrack),
                Margin = new Thickness(0, 7, 0, 6), ClipToBounds = true
            };
            _bar5Fill = new Border
            {
                Height = 6, CornerRadius = new CornerRadius(3),
                HorizontalAlignment = HorizontalAlignment.Left, Width = 0,
                Background = Theme.FreezeBrush(_palette.Accent)
            };
            _bar5Track.Child = _bar5Fill;
            limSp.Children.Add(_bar5Track);

            _resetLine = new TextBlock
            {
                Text = Loc.T("Сброс: определяю…", "Reset: detecting…"),
                FontFamily = Theme.UiFont, FontSize = 11.1,
                Foreground = Theme.FreezeBrush(_palette.ValueText),
                Margin = new Thickness(0, 0, 0, 7)
            };
            limSp.Children.Add(_resetLine);

            Grid spHdr = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            spHdr.Children.Add(new TextBlock
            {
                Text = Loc.T("ИСТОРИЯ ОСТАТКА", "REMAINING HISTORY"),
                FontFamily = Theme.UiFont, FontSize = 8.8, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.MutedText)
            });
            spHdr.Children.Add(new TextBlock
            {
                Text = "0–100%",
                FontFamily = Theme.UiFont, FontSize = 8.8,
                Foreground = Theme.FreezeBrush(_palette.MutedText),
                HorizontalAlignment = HorizontalAlignment.Right
            });
            limSp.Children.Add(spHdr);

            Border chartWrap = new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = Theme.FreezeBrush(_palette.CardAltBg),
                Padding = new Thickness(2, 1, 2, 1),
                Height = 46,
                Margin = new Thickness(0, 0, 0, 8)
            };
            _spark5 = new SparklineGraph();
            chartWrap.Child = _spark5;
            limSp.Children.Add(chartWrap);

            Grid wRow = new Grid();
            wRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            wRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            wRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _weeklyPctText = new TextBlock
            {
                Text = Loc.T("Недельный: —", "Weekly: —"),
                FontFamily = Theme.UiFont, FontSize = 10.2, FontWeight = FontWeights.Medium,
                Foreground = Theme.FreezeBrush(_palette.LabelText), VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(_weeklyPctText, 0);
            wRow.Children.Add(_weeklyPctText);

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

            _weeklyResetText = new TextBlock
            {
                Text = "",
                FontFamily = Theme.UiFont, FontSize = 9.8,
                Foreground = Theme.FreezeBrush(_palette.MutedText), VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            Grid.SetColumn(_weeklyResetText, 2);
            wRow.Children.Add(_weeklyResetText);
            limSp.Children.Add(wRow);

            limCard.Child = limSp;
            _root.Children.Add(limCard);

            // --- CARD 2: MULTI-CHAT CHECKLIST ---
            Border chatCard = MakeCard(new Thickness(12, 10, 8, 10), new Thickness(0, 0, 0, 9));
            StackPanel chSp = new StackPanel();

            Grid chHdr = new Grid { Margin = new Thickness(0, 0, 4, 6) };
            _selCountText = new TextBlock
            {
                Text = Loc.T("ЧАТЫ ДЛЯ ПРОДОЛЖЕНИЯ", "CHATS TO CONTINUE"),
                FontFamily = Theme.UiFont, FontSize = 9.5, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.LabelText), VerticalAlignment = VerticalAlignment.Center
            };
            chHdr.Children.Add(_selCountText);

            TextBlock refTxt = new TextBlock
            {
                Text = Loc.T("⟳ Обновить", "⟳ Refresh"),
                FontFamily = Theme.UiFont, FontSize = 9.8,
                Foreground = Theme.FreezeBrush(_palette.ValueText)
            };
            Border refBtn = MakePillButton(refTxt, _palette.ButtonBg, _palette.CardBorder, new Thickness(7, 2, 7, 2), delegate
            {
                _lastChatListKey = null;
                if (RefreshThreadsRequested != null) RefreshThreadsRequested();
            });
            refBtn.HorizontalAlignment = HorizontalAlignment.Right;
            chHdr.Children.Add(refBtn);
            chSp.Children.Add(chHdr);

            ScrollViewer sv = new ScrollViewer
            {
                MaxHeight = 148,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 4, 0)
            };
            _chatListPanel = new StackPanel();
            sv.Content = _chatListPanel;
            chSp.Children.Add(sv);
            chatCard.Child = chSp;
            _root.Children.Add(chatCard);

            // --- CARD 3: AUTO-CONTINUE CONTROLS ---
            Border actCard = MakeCard(new Thickness(12, 10, 12, 10), new Thickness(0, 0, 0, 9));
            StackPanel actSp = new StackPanel();

            _autoToggle = BuildCheckRow(
                Loc.T("Автоматически продолжать после сброса", "Auto-continue after limit reset"),
                _config.AutoEnabled, true, delegate
                {
                    _config.AutoEnabled = !_config.AutoEnabled;
                    _config.Save();
                    UpdateCheckVisual(_autoToggle, _config.AutoEnabled);
                    if (SettingsChanged != null) SettingsChanged();
                });
            actSp.Children.Add(_autoToggle);

            _onlyLimitToggle = BuildCheckRow(
                Loc.T("Только если чат остановился из-за лимита", "Only when stopped by usage limit"),
                _config.OnlyOnLimit, false, delegate
                {
                    _config.OnlyOnLimit = !_config.OnlyOnLimit;
                    _config.Save();
                    UpdateCheckVisual(_onlyLimitToggle, _config.OnlyOnLimit);
                    if (SettingsChanged != null) SettingsChanged();
                });
            actSp.Children.Add(_onlyLimitToggle);

            Grid msgRow = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            msgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            msgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            msgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            msgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });

            msgRow.Children.Add(new TextBlock
            {
                Text = Loc.T("Текст:", "Text:"),
                FontFamily = Theme.UiFont, FontSize = 10.5,
                Foreground = Theme.FreezeBrush(_palette.MutedText),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0)
            });

            _msgBox = MakeTextBox(_config.Message);
            _msgBox.LostFocus += delegate { SaveInputs(); };
            Border msgWrap = WrapInput(_msgBox);
            Grid.SetColumn(msgWrap, 1);
            msgWrap.Margin = new Thickness(0, 0, 8, 0);
            msgRow.Children.Add(msgWrap);

            TextBlock bufLbl = new TextBlock
            {
                Text = Loc.T("+сек:", "+sec:"),
                FontFamily = Theme.UiFont, FontSize = 10.0,
                Foreground = Theme.FreezeBrush(_palette.MutedText),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0)
            };
            Grid.SetColumn(bufLbl, 2);
            msgRow.Children.Add(bufLbl);

            _bufBox = MakeTextBox(_config.BufferSec.ToString());
            _bufBox.TextAlignment = TextAlignment.Center;
            _bufBox.LostFocus += delegate { SaveInputs(); };
            Border bufWrap = WrapInput(_bufBox);
            Grid.SetColumn(bufWrap, 3);
            msgRow.Children.Add(bufWrap);
            actSp.Children.Add(msgRow);

            Grid methRow = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            methRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            methRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            methRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border segMode = new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = Theme.FreezeBrush(_palette.CardAltBg),
                Padding = new Thickness(2)
            };
            StackPanel segSp = new StackPanel { Orientation = Orientation.Horizontal };
            _modeUiPill = MakeSegPill(Loc.T("Окно Codex", "Codex UI"), delegate
            {
                _config.SendMethod = "ui"; _config.Save(); UpdateToggleHighlights();
            });
            _modeCliPill = MakeSegPill("CLI queue", delegate
            {
                _config.SendMethod = "cli"; _config.Save(); UpdateToggleHighlights();
            });
            segSp.Children.Add(_modeUiPill);
            segSp.Children.Add(_modeCliPill);
            segMode.Child = segSp;
            Grid.SetColumn(segMode, 0);
            methRow.Children.Add(segMode);

            StackPanel calBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _calBtnText = new TextBlock
            {
                Text = _isCalibrating ? Loc.T("Кликни в поле…", "Click box…") : Loc.T("🎯 Указать поле", "🎯 Pick box"),
                FontFamily = Theme.UiFont, FontSize = 9.8, Foreground = Theme.FreezeBrush(_palette.ValueText)
            };
            _calBtn = MakePillButton(_calBtnText, _palette.ButtonBg, _palette.CardBorder, new Thickness(7, 3, 7, 3), delegate
            {
                if (CalibrateRequested != null) CalibrateRequested();
            });
            _calBtn.Margin = new Thickness(0, 0, 4, 0);
            calBtns.Children.Add(_calBtn);

            TextBlock testTxt = new TextBlock { Text = Loc.T("👁 Точка", "👁 Test"), FontFamily = Theme.UiFont, FontSize = 9.8, Foreground = Theme.FreezeBrush(_palette.ValueText) };
            Border testBtn = MakePillButton(testTxt, _palette.ButtonBg, _palette.CardBorder, new Thickness(7, 3, 7, 3), delegate
            {
                if (TestPointRequested != null) TestPointRequested();
            });
            calBtns.Children.Add(testBtn);
            Grid.SetColumn(calBtns, 2);
            methRow.Children.Add(calBtns);
            actSp.Children.Add(methRow);

            _calInfoText = new TextBlock
            {
                FontFamily = Theme.UiFont, FontSize = 9.4,
                Foreground = Theme.FreezeBrush(_palette.MutedText),
                Margin = new Thickness(2, 0, 0, 7)
            };
            actSp.Children.Add(_calInfoText);
            UpdateCalibrationLabel();

            _sendNowText = new TextBlock
            {
                Text = _isSending ? Loc.T("Отправляю…", "Sending…") : Loc.T("Продолжить выбранные сейчас", "Continue selected now"),
                FontFamily = Theme.UiFont, FontSize = 11.4, FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center
            };
            LinearGradientBrush ctaGrad = new LinearGradientBrush(
                Color.FromRgb(0x7C, 0x3A, 0xED),
                Color.FromRgb(0x63, 0x66, 0xF1),
                new Point(0, 0), new Point(1, 0));
            ctaGrad.Freeze();
            _sendNowBtn = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = ctaGrad,
                Padding = new Thickness(10, 7, 10, 7),
                Child = _sendNowText,
                Cursor = Cursors.Hand
            };
            _sendNowBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                SaveInputs();
                if (ContinueNowRequested != null) ContinueNowRequested();
            };
            actSp.Children.Add(_sendNowBtn);

            _logLine = new TextBlock
            {
                Text = string.IsNullOrEmpty(_statusLogText) ? Loc.T("Мониторинг активен", "Monitoring active") : _statusLogText,
                FontFamily = Theme.UiFont, FontSize = 9.5,
                Foreground = Theme.FreezeBrush(_palette.MutedText),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(2, 6, 2, 0)
            };
            actSp.Children.Add(_logLine);

            actCard.Child = actSp;
            _root.Children.Add(actCard);

            // --- FOOTER BAR (clean, symmetrical — no Left/Tray toggle) ---
            Grid f1 = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            f1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            f1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border laySeg = new Border { CornerRadius = new CornerRadius(8), Background = Theme.FreezeBrush(_palette.CardBg), BorderBrush = Theme.FreezeBrush(_palette.CardBorder), BorderThickness = new Thickness(1), Padding = new Thickness(2) };
            StackPanel laySp = new StackPanel { Orientation = Orientation.Horizontal };
            _layoutStackedPill = MakeSegPill(Loc.T("2 стр.", "2 rows"), delegate { _config.SetLayoutMode(WidgetLayoutMode.Stacked); _config.Save(); UpdateToggleHighlights(); if (LayoutChanged != null) LayoutChanged(); });
            _layoutHorizPill = MakeSegPill(Loc.T("1 стр.", "1 row"), delegate { _config.SetLayoutMode(WidgetLayoutMode.Horizontal); _config.Save(); UpdateToggleHighlights(); if (LayoutChanged != null) LayoutChanged(); });
            _layoutCompactPill = MakeSegPill(Loc.T("Комп.", "Mini"), delegate { _config.SetLayoutMode(WidgetLayoutMode.Compact); _config.Save(); UpdateToggleHighlights(); if (LayoutChanged != null) LayoutChanged(); });
            laySp.Children.Add(_layoutStackedPill);
            laySp.Children.Add(_layoutHorizPill);
            laySp.Children.Add(_layoutCompactPill);
            laySeg.Child = laySp;
            laySeg.HorizontalAlignment = HorizontalAlignment.Left;
            Grid.SetColumn(laySeg, 0);
            f1.Children.Add(laySeg);

            TextBlock bgTxt = new TextBlock { Text = Loc.T("🎨  Фон виджета", "🎨  Pill style"), FontFamily = Theme.UiFont, FontSize = 10.3, Foreground = Theme.FreezeBrush(_palette.ValueText) };
            Border bgBtn = MakePillButton(bgTxt, _palette.CardBg, _palette.CardBorder, new Thickness(12, 5, 12, 5), delegate
            {
                if (ColorDialogRequested != null) ColorDialogRequested();
            });
            Grid.SetColumn(bgBtn, 1);
            f1.Children.Add(bgBtn);
            _root.Children.Add(f1);

            Grid f2 = new Grid();
            f2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            f2.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel autoSp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            _autostartDot = new Ellipse { Width = 6.5, Height = 6.5, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            _autostartText = new TextBlock { Text = Loc.T("Автозапуск", "Autostart"), FontFamily = Theme.UiFont, FontSize = 10.6, Foreground = Theme.FreezeBrush(_palette.ValueText) };
            autoSp.Children.Add(_autostartDot);
            autoSp.Children.Add(_autostartText);
            _autostartBtn = MakePillButton(autoSp, _palette.CardBg, _palette.CardBorder, new Thickness(12, 6, 12, 6), delegate
            {
                Interop.SetAutostart(!Interop.IsAutostartEnabled());
                UpdateToggleHighlights();
                if (SettingsChanged != null) SettingsChanged();
            });
            _autostartBtn.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(_autostartBtn, 0);
            f2.Children.Add(_autostartBtn);

            TextBlock exitTxt = new TextBlock { Text = Loc.T("Выход", "Exit"), FontFamily = Theme.UiFont, FontSize = 10.6, Foreground = Theme.FreezeBrush(_palette.ValueText) };
            Border exitBtn = MakePillButton(exitTxt, _palette.CardBg, _palette.CardBorder, new Thickness(18, 6, 18, 6), delegate
            {
                if (ExitRequested != null) ExitRequested();
            });
            Grid.SetColumn(exitBtn, 1);
            f2.Children.Add(exitBtn);
            _root.Children.Add(f2);

            UpdateToggleHighlights();
        }

        private void SaveInputs()
        {
            if (_msgBox != null)
            {
                string m = _msgBox.Text.Trim();
                if (m.Length > 0) _config.Message = m;
            }
            if (_bufBox != null)
            {
                int b;
                if (int.TryParse(_bufBox.Text.Trim(), out b))
                    _config.BufferSec = Math.Max(5, Math.Min(600, b));
                _bufBox.Text = _config.BufferSec.ToString();
            }
            _config.Save();
        }

        private void UpdateCalibrationLabel()
        {
            if (_calInfoText == null) return;
            if (_config.Calibrated)
            {
                _calInfoText.Text = Loc.T(
                    string.Format("Поле ввода: откалибровано ({0}px справа, {1}px снизу)", _config.OffsetFromRight, _config.OffsetFromBottom),
                    string.Format("Composer point: calibrated ({0}px right, {1}px bottom)", _config.OffsetFromRight, _config.OffsetFromBottom));
                _calInfoText.Foreground = Theme.FreezeBrush(Color.FromRgb(0x34, 0xD3, 0x99));
            }
            else
            {
                _calInfoText.Text = Loc.T(
                    string.Format("Поле ввода: по умолчанию ({0}px справа, {1}px снизу)", _config.OffsetFromRight, _config.OffsetFromBottom),
                    string.Format("Composer point: default ({0}px right, {1}px bottom)", _config.OffsetFromRight, _config.OffsetFromBottom));
                _calInfoText.Foreground = Theme.FreezeBrush(_palette.MutedText);
            }
        }

        private Border MakeCard(Thickness pad, Thickness margin)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = Theme.FreezeBrush(_palette.CardBg),
                BorderBrush = Theme.FreezeBrush(_palette.CardBorder),
                BorderThickness = new Thickness(1),
                Padding = pad,
                Margin = margin
            };
        }

        private Border MakePillButton(UIElement child, Color bg, Color border, Thickness pad, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = Theme.FreezeBrush(bg),
                BorderBrush = Theme.FreezeBrush(border),
                BorderThickness = new Thickness(1),
                Padding = pad,
                Child = child,
                Cursor = Cursors.Hand
            };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return b;
        }

        private Border MakeSegPill(string text, Action onClick)
        {
            TextBlock tb = new TextBlock
            {
                Text = text, FontFamily = Theme.UiFont, FontSize = 10.0,
                Foreground = Theme.FreezeBrush(_palette.MutedText),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Border b = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 4, 9, 4),
                Child = tb,
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return b;
        }

        private Border BuildCheckRow(string text, bool isChecked, bool bold, Action onToggle)
        {
            Border wrap = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand, Padding = new Thickness(0, 2, 0, 2) };
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal };
            Border box = new Border
            {
                Width = 15, Height = 15, CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            box.Child = new TextBlock
            {
                Text = "✓", FontFamily = Theme.UiFont, FontSize = 10, FontWeight = FontWeights.Bold,
                Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -1, 0, 0)
            };
            sp.Children.Add(box);
            sp.Children.Add(new TextBlock
            {
                Text = text, FontFamily = Theme.UiFont,
                FontSize = bold ? 10.8 : 9.8,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = Theme.FreezeBrush(bold ? _palette.ValueText : _palette.MutedText),
                VerticalAlignment = VerticalAlignment.Center
            });
            wrap.Child = sp;
            wrap.Tag = box;
            UpdateCheckVisual(wrap, isChecked);
            wrap.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onToggle != null) onToggle();
            };
            return wrap;
        }

        private void UpdateCheckVisual(Border row, bool isChecked)
        {
            if (row == null) return;
            Border box = row.Tag as Border;
            if (box == null) return;
            box.Background = Theme.FreezeBrush(isChecked ? _palette.Accent : _palette.CardAltBg);
            box.BorderBrush = Theme.FreezeBrush(isChecked ? _palette.Accent : _palette.CardBorder);
            TextBlock tb = box.Child as TextBlock;
            if (tb != null) tb.Visibility = isChecked ? Visibility.Visible : Visibility.Hidden;
        }

        private TextBox MakeTextBox(string val)
        {
            return new TextBox
            {
                Text = val ?? "",
                FontFamily = Theme.UiFont,
                FontSize = 10.8,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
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

        private void SetSegActive(Border b, bool active)
        {
            if (b == null) return;
            b.Background = Theme.FreezeBrush(active ? _palette.ButtonActiveBg : Colors.Transparent);
            TextBlock tb = b.Child as TextBlock;
            if (tb != null)
            {
                tb.Foreground = Theme.FreezeBrush(active ? _palette.ValueText : _palette.MutedText);
                tb.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }

        private void UpdateToggleHighlights()
        {
            WidgetLayoutMode mode = _config.GetLayoutMode();
            SetSegActive(_layoutStackedPill, mode == WidgetLayoutMode.Stacked);
            SetSegActive(_layoutHorizPill, mode == WidgetLayoutMode.Horizontal);
            SetSegActive(_layoutCompactPill, mode == WidgetLayoutMode.Compact);
            SetSegActive(_modeUiPill, _config.SendMethod != "cli");
            SetSegActive(_modeCliPill, _config.SendMethod == "cli");

            bool autoOn = Interop.IsAutostartEnabled();
            if (_autostartBtn != null)
            {
                _autostartBtn.Background = Theme.FreezeBrush(autoOn ? Color.FromArgb(0x28, 0x34, 0xD3, 0x99) : _palette.CardBg);
                _autostartBtn.BorderBrush = Theme.FreezeBrush(autoOn ? Color.FromArgb(0x66, 0x34, 0xD3, 0x99) : _palette.CardBorder);
            }
            if (_autostartDot != null)
                _autostartDot.Fill = Theme.FreezeBrush(autoOn ? Color.FromRgb(0x34, 0xD3, 0x99) : _palette.MutedText);
        }

        public void UpdateSnapshot(CodexSnapshot snap)
        {
            _snapshot = snap ?? new CodexSnapshot();
            long now = CodexMonitor.NowEpoch();

            if (_snapshot.WeeklyBlocked)
            {
                _badgeDot.Fill = Theme.FreezeBrush(Color.FromRgb(0xEF, 0x44, 0x44));
                _badgeText.Text = Loc.T("Недельный лимит", "Weekly limit");
            }
            else if (_snapshot.AnySelectedLimit5h)
            {
                _badgeDot.Fill = Theme.FreezeBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
                _badgeText.Text = Loc.T("Жду сброса", "Waiting reset");
            }
            else if (_snapshot.AnySelectedWorking)
            {
                _badgeDot.Fill = Theme.FreezeBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
                _badgeText.Text = Loc.T("Работает", "Working");
            }
            else
            {
                _badgeDot.Fill = Theme.FreezeBrush(Color.FromRgb(0x34, 0xD3, 0x99));
                _badgeText.Text = "Live";
            }

            string plan = string.IsNullOrEmpty(_snapshot.PlanType) ? "Plus" :
                (char.ToUpper(_snapshot.PlanType[0]) + _snapshot.PlanType.Substring(1));
            _planLine.Text = Loc.T("План " + plan, plan + " plan");

            double rem5 = _snapshot.Remaining5hPct;
            Color qCol = _snapshot.HasRateLimits ? Theme.GetQuotaColor(rem5, _isLight) : _palette.MutedText;
            _pct5Big.Text = _snapshot.HasRateLimits ? (Math.Round(rem5).ToString("0") + "%") : "—%";
            _pct5Big.Foreground = Theme.FreezeBrush(_snapshot.HasRateLimits ? qCol : _palette.MutedText);

            double trackW5 = _bar5Track.ActualWidth > 10 ? _bar5Track.ActualWidth : 344;
            _bar5Fill.Width = _snapshot.HasRateLimits ? Math.Max(0, trackW5 * (rem5 / 100.0)) : 0;
            _bar5Fill.Background = Theme.FreezeBrush(qCol);

            if (_snapshot.EffectiveResetEpoch.HasValue)
            {
                long ep = _snapshot.EffectiveResetEpoch.Value;
                DateTime dt = CodexMonitor.EpochToLocal(ep);
                long sendAt = ep + _config.BufferSec;
                if (now < ep)
                {
                    _resetLine.Text = Loc.T(
                        string.Format("Сброс в {0}  ·  через {1}", dt.ToString("HH:mm:ss"), Theme.FormatDuration(ep - now)),
                        string.Format("Resets at {0}  ·  in {1}", dt.ToString("HH:mm:ss"), Theme.FormatDuration(ep - now)));
                    _resetLine.Foreground = Theme.FreezeBrush(_palette.ValueText);
                }
                else if (now < sendAt)
                {
                    _resetLine.Text = Loc.T(
                        string.Format("Сброс прошёл! Пауза: {0}", Theme.FormatDuration(sendAt - now)),
                        string.Format("Reset passed! Buffer: {0}", Theme.FormatDuration(sendAt - now)));
                    _resetLine.Foreground = Theme.FreezeBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
                }
                else
                {
                    _resetLine.Text = Loc.T(
                        string.Format("Окно сбросилось в {0}", dt.ToString("HH:mm:ss")),
                        string.Format("Window reset at {0}", dt.ToString("HH:mm:ss")));
                    _resetLine.Foreground = Theme.FreezeBrush(Color.FromRgb(0x34, 0xD3, 0x99));
                }
            }
            else
            {
                _resetLine.Text = Loc.T("Сброс: нет данных", "Reset: no data");
                _resetLine.Foreground = Theme.FreezeBrush(_palette.MutedText);
            }

            _spark5.Update(_snapshot.Remaining5hHistory, qCol, _palette.ChartGrid, _config.HistorySize);

            double rem7 = _snapshot.RemainingWeeklyPct;
            Color wCol = Theme.GetWeeklyColor(rem7, _isLight);
            _weeklyPctText.Text = _snapshot.HasRateLimits
                ? Loc.T(string.Format("Нед.: {0:0}%", rem7), string.Format("Weekly: {0:0}%", rem7))
                : Loc.T("Нед.: —", "Weekly: —");
            double trackW7 = _bar7Track.ActualWidth > 10 ? _bar7Track.ActualWidth : 160;
            _bar7Fill.Width = _snapshot.HasRateLimits ? Math.Max(0, trackW7 * (rem7 / 100.0)) : 0;
            _bar7Fill.Background = Theme.FreezeBrush(wCol);
            _weeklyResetText.Text = _snapshot.ResetWeeklyEpoch.HasValue
                ? Loc.T("до " + CodexMonitor.EpochToLocal(_snapshot.ResetWeeklyEpoch.Value).ToString("dd.MM HH:mm"),
                        "until " + CodexMonitor.EpochToLocal(_snapshot.ResetWeeklyEpoch.Value).ToString("MM/dd HH:mm"))
                : "";

            System.Text.StringBuilder keySb = new System.Text.StringBuilder();
            keySb.Append(Loc.IsRu ? "R|" : "E|");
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

            _selCountText.Text = Loc.T(
                string.Format("ЧАТЫ ДЛЯ ПРОДОЛЖЕНИЯ  ({0})", sel.Count),
                string.Format("CHATS TO CONTINUE  ({0})", sel.Count));
            UpdateToggleHighlights();
        }

        private void RebuildChatList(List<ThreadInfo> threads, HashSet<string> sel, long now)
        {
            _chatListPanel.Children.Clear();
            if (threads.Count == 0)
            {
                _chatListPanel.Children.Add(new TextBlock
                {
                    Text = Loc.T("Чаты Codex пока не найдены", "No Codex chats found yet"),
                    FontFamily = Theme.UiFont, FontSize = 10.5,
                    Foreground = Theme.FreezeBrush(_palette.MutedText),
                    Margin = new Thickness(4, 10, 4, 10)
                });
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
                {
                    dotCol = _palette.MutedText; subCol = _palette.MutedText;
                    stText = Loc.T("старый лимит (до сброса)", "old limit hit");
                }
                else if (ti.State == ThreadStateKind.LongLimit)
                {
                    dotCol = Color.FromRgb(0xEF, 0x44, 0x44); subCol = dotCol;
                    long? eff = CodexMonitor.ComputeEffectiveReset(ti, _snapshot);
                    stText = eff.HasValue && (eff.Value - now) > 6 * 3600
                        ? Loc.T("лимит до " + CodexMonitor.EpochToLocal(eff.Value).ToString("dd.MM HH:mm"),
                                "limit until " + CodexMonitor.EpochToLocal(eff.Value).ToString("MM/dd HH:mm"))
                        : Loc.T("недельный лимит", "weekly limit");
                }
                else if (ti.State == ThreadStateKind.Limit5h)
                { dotCol = Color.FromRgb(0xF5, 0x9E, 0x0B); subCol = dotCol; stText = Loc.T("ждёт сброса 5ч", "waiting 5h reset"); }
                else if (ti.State == ThreadStateKind.Completed)
                { dotCol = Color.FromRgb(0x34, 0xD3, 0x99); subCol = _palette.MutedText; stText = Loc.T("завершён", "completed"); }
                else if (ti.State == ThreadStateKind.Aborted)
                { dotCol = _palette.MutedText; subCol = _palette.MutedText; stText = Loc.T("остановлен", "stopped"); }
                else
                { dotCol = _palette.MutedText; subCol = _palette.MutedText; stText = Loc.T("ожидание", "idle"); }

                Border row = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Background = Theme.FreezeBrush(isSel ? _palette.CardSelectedBg : _palette.CardAltBg),
                    BorderBrush = Theme.FreezeBrush(isSel ? _palette.Accent : _palette.CardBorder),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(8, 6, 6, 6),
                    Margin = new Thickness(0, 0, 0, 4),
                    Cursor = Cursors.Hand
                };

                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Border chk = new Border
                {
                    Width = 16, Height = 16, CornerRadius = new CornerRadius(4),
                    Background = Theme.FreezeBrush(isSel ? _palette.Accent : _palette.CardBg),
                    BorderBrush = Theme.FreezeBrush(isSel ? _palette.Accent : _palette.CardBorder),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 7, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                chk.Child = new TextBlock
                {
                    Text = isSel ? "✓" : "", FontFamily = Theme.UiFont, FontSize = 10, FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, -1, 0, 0)
                };
                Grid.SetColumn(chk, 0);
                g.Children.Add(chk);

                Ellipse dot = new Ellipse
                {
                    Width = 6.5, Height = 6.5, Fill = Theme.FreezeBrush(dotCol),
                    Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(dot, 1);
                g.Children.Add(dot);

                StackPanel textSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                textSp.Children.Add(new TextBlock
                {
                    Text = ti.Title, FontFamily = Theme.UiFont, FontSize = 10.6,
                    Foreground = Theme.FreezeBrush(_palette.ValueText),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                string projPrefix = string.IsNullOrEmpty(ti.Project) ? "" : (ti.Project + " · ");
                textSp.Children.Add(new TextBlock
                {
                    Text = projPrefix + stText, FontFamily = Theme.UiFont, FontSize = 8.9,
                    Foreground = Theme.FreezeBrush(subCol),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                Grid.SetColumn(textSp, 2);
                g.Children.Add(textSp);

                Border openBtn = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Background = Brushes.Transparent,
                    Padding = new Thickness(6, 3, 6, 3),
                    Margin = new Thickness(4, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = Loc.T("Открыть этот чат в Codex", "Open this chat in Codex"),
                    Child = new TextBlock { Text = "↗", FontFamily = Theme.UiFont, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Theme.FreezeBrush(_palette.MutedText) }
                };
                openBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    CodexMonitor.OpenThreadDeepLink(tid);
                };
                Grid.SetColumn(openBtn, 3);
                g.Children.Add(openBtn);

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
            Grid.SetColumn(title, 0);
            hdr.Children.Add(title);

            Border closeBtn = MakeWalletBtn("✕", pal, false, new Thickness(8, 3, 8, 3), delegate { if (onClose != null) onClose(); });
            Grid.SetColumn(closeBtn, 1);
            hdr.Children.Add(closeBtn);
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
            Border card = new Border
            {
                CornerRadius = new CornerRadius(8), Background = Theme.FreezeBrush(pal.CardBg),
                BorderBrush = Theme.FreezeBrush(pal.CardBorder), BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 7)
            };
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
                Child = new TextBlock { Text = text, FontFamily = Theme.UiFont, FontSize = 10.5, Foreground = Theme.FreezeBrush(accent ? Colors.White : pal.ValueText) }
            };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (onClick != null) onClick(); };
            return b;
        }

        public static void ShowPillStyleDialog(AppConfig cfg, CodexSnapshot snap, bool isLight, Action onLivePreview)
        {
            Palette pal = Palette.Create(isLight);
            string origStyle = cfg.GetEffectivePillStyle();
            string origColor = cfg.PillCustomColor ?? "#1A1B24";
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
                Margin = new Thickness(14), CornerRadius = new CornerRadius(14),
                Background = Theme.FreezeBrush(pal.PopupBg),
                BorderBrush = Theme.FreezeBrush(pal.PopupBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(18, 15, 18, 16),
                Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Opacity = isLight ? 0.24 : 0.62, Color = Colors.Black }
            };
            StackPanel sp = new StackPanel();

            // Header
            Grid hdr = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            hdr.Children.Add(new TextBlock
            {
                Text = Loc.T("Фон виджета", "Widget background"),
                FontFamily = Theme.DisplayFont, FontSize = 15, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(pal.ValueText), VerticalAlignment = VerticalAlignment.Center
            });
            Border xBtn = MakeWalletBtn("✕", pal, false, new Thickness(8, 3, 8, 3), delegate { dlg.Tag = "cancel"; dlg.Close(); });
            xBtn.HorizontalAlignment = HorizontalAlignment.Right;
            hdr.Children.Add(xBtn);
            sp.Children.Add(hdr);

            // Live taskbar pill preview strip
            Border strip = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = Theme.FreezeBrush(isLight ? Color.FromRgb(0xE8, 0xEC, 0xF3) : Color.FromRgb(0x0E, 0x10, 0x15)),
                BorderBrush = Theme.FreezeBrush(pal.CardBorder),
                BorderThickness = new Thickness(1),
                Height = 70, Margin = new Thickness(0, 0, 0, 12)
            };
            Grid prevHost = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Border prevPill = new Border
            {
                CornerRadius = new CornerRadius(9),
                Height = 38, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = prevHost
            };
            strip.Child = prevPill;
            sp.Children.Add(strip);

            // Compact preset pills (no window reopen!)
            string[] ids = { "transparent", "subtle", "dark", "light", "custom" };
            string[] names = {
                Loc.T("Прозр.", "Clear"),
                Loc.T("Стекло", "Glass"),
                Loc.T("Тёмн.", "Dark"),
                Loc.T("Светл.", "Light"),
                Loc.T("Свой", "Custom")
            };
            Border presetWrap = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = Theme.FreezeBrush(pal.CardAltBg),
                BorderBrush = Theme.FreezeBrush(pal.CardBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(2), Margin = new Thickness(0, 0, 0, 12)
            };
            UniformGrid presetGrid = new UniformGrid { Columns = 5 };
            Border[] presetBtns = new Border[ids.Length];
            presetWrap.Child = presetGrid;
            sp.Children.Add(presetWrap);

            // Color label + HEX pill
            Grid colHdr = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            colHdr.Children.Add(new TextBlock
            {
                Text = Loc.T("ЦВЕТ", "COLOR"),
                FontFamily = Theme.UiFont, FontSize = 9.5, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(pal.MutedText), VerticalAlignment = VerticalAlignment.Center
            });
            Border hexBadge = new Border
            {
                CornerRadius = new CornerRadius(99),
                Background = Theme.FreezeBrush(pal.CardBg),
                BorderBrush = Theme.FreezeBrush(pal.CardBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 2, 9, 2),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            StackPanel hexSp = new StackPanel { Orientation = Orientation.Horizontal };
            Border hexDot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            TextBlock hexTxt = new TextBlock { Text = curColor, FontFamily = Theme.MonoFont, FontSize = 10.2, Foreground = Theme.FreezeBrush(pal.ValueText), VerticalAlignment = VerticalAlignment.Center };
            hexSp.Children.Add(hexDot);
            hexSp.Children.Add(hexTxt);
            hexBadge.Child = hexSp;
            colHdr.Children.Add(hexBadge);
            sp.Children.Add(colHdr);

            // 8 rounded swatches
            string[] swatches = { "#0E1015", "#1F222C", "#334155", "#1D4ED8", "#0D9488", "#7C3AED", "#BE123C", "#F1F5F9" };
            UniformGrid swGrid = new UniformGrid { Columns = 8, Margin = new Thickness(0, 0, 0, 14) };
            Border[] swRings = new Border[swatches.Length];
            for (int i = 0; i < swatches.Length; i++)
            {
                string hex = swatches[i];
                Color sc; AppConfig.TryParseHexRgb(hex, out sc);
                Border innerSw = new Border
                {
                    Width = 28, Height = 28, CornerRadius = new CornerRadius(7),
                    Background = Theme.FreezeBrush(sc),
                    BorderBrush = Theme.FreezeBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)),
                    BorderThickness = new Thickness(1)
                };
                Border ring = new Border
                {
                    Padding = new Thickness(2), CornerRadius = new CornerRadius(9),
                    BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent,
                    HorizontalAlignment = HorizontalAlignment.Center, Cursor = Cursors.Hand,
                    Child = innerSw
                };
                swRings[i] = ring;
                swGrid.Children.Add(ring);
            }
            sp.Children.Add(swGrid);

            // Custom sleek opacity slider (zero default white WPF look!)
            Grid opHdr = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            opHdr.Children.Add(new TextBlock
            {
                Text = Loc.T("Непрозрачность", "Opacity"),
                FontFamily = Theme.UiFont, FontSize = 11, Foreground = Theme.FreezeBrush(pal.MutedText)
            });
            TextBlock opVal = new TextBlock
            {
                Text = curOpacity + "%",
                FontFamily = Theme.UiFont, FontSize = 11, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(pal.ValueText), HorizontalAlignment = HorizontalAlignment.Right
            };
            opHdr.Children.Add(opVal);
            sp.Children.Add(opHdr);

            Border slTrack = new Border
            {
                Height = 20, Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 12)
            };
            Grid slGrid = new Grid();
            Border slBgBar = new Border
            {
                Height = 4, CornerRadius = new CornerRadius(2),
                Background = Theme.FreezeBrush(pal.BarTrack), VerticalAlignment = VerticalAlignment.Center
            };
            Border slFillBar = new Border
            {
                Height = 4, CornerRadius = new CornerRadius(2),
                Background = Theme.FreezeBrush(pal.Accent), HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            Ellipse slThumb = new Ellipse
            {
                Width = 14, Height = 14, Fill = Brushes.White,
                Stroke = Theme.FreezeBrush(pal.Accent), StrokeThickness = 2,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center
            };
            slGrid.Children.Add(slBgBar);
            slGrid.Children.Add(slFillBar);
            slGrid.Children.Add(slThumb);
            slTrack.Child = slGrid;
            sp.Children.Add(slTrack);

            // Sleek toggle switch: Thin border
            Grid bdRow = new Grid { Margin = new Thickness(0, 0, 0, 15), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            bdRow.Children.Add(new TextBlock
            {
                Text = Loc.T("Тонкая рамка", "Thin border"),
                FontFamily = Theme.UiFont, FontSize = 11.4, Foreground = Theme.FreezeBrush(pal.ValueText),
                VerticalAlignment = VerticalAlignment.Center
            });
            Border swTrack = new Border
            {
                Width = 38, Height = 20, CornerRadius = new CornerRadius(10),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(2)
            };
            Ellipse swKnob = new Ellipse { Width = 16, Height = 16, Fill = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            swTrack.Child = swKnob;
            bdRow.Children.Add(swTrack);
            sp.Children.Add(bdRow);

            // Helper: update all visuals in-place (instant, zero disk I/O, zero reopen!)
            Action refreshVisuals = delegate
            {
                cfg.PillStyle = curStyle;
                cfg.PillCustomColor = curColor;
                cfg.PillCustomOpacity = curOpacity;
                cfg.PillShowBorder = curBorder;

                for (int i = 0; i < ids.Length; i++)
                {
                    bool act = ids[i] == curStyle;
                    presetBtns[i].Background = Theme.FreezeBrush(act ? pal.ButtonActiveBg : Colors.Transparent);
                    TextBlock tb = presetBtns[i].Child as TextBlock;
                    if (tb != null)
                    {
                        tb.Foreground = Theme.FreezeBrush(act ? pal.ValueText : pal.MutedText);
                        tb.FontWeight = act ? FontWeights.SemiBold : FontWeights.Normal;
                    }
                }

                Color hexC; AppConfig.TryParseHexRgb(curColor, out hexC);
                hexDot.Background = Theme.FreezeBrush(hexC);
                hexTxt.Text = curColor.ToUpperInvariant();
                for (int i = 0; i < swatches.Length; i++)
                {
                    bool eq = string.Equals(swatches[i], curColor, StringComparison.OrdinalIgnoreCase) && curStyle == "custom";
                    swRings[i].BorderBrush = Theme.FreezeBrush(eq ? pal.Accent : Colors.Transparent);
                }

                opVal.Text = curOpacity + "%";
                double totalW = slGrid.ActualWidth > 20 ? slGrid.ActualWidth : 344;
                double frac = Math.Max(0, Math.Min(1.0, curOpacity / 100.0));
                slFillBar.Width = totalW * frac;
                slThumb.Margin = new Thickness(Math.Max(0, Math.Min(totalW - 14, totalW * frac - 7)), 0, 0, 0);

                swTrack.Background = Theme.FreezeBrush(curBorder ? pal.Accent : pal.BarTrack);
                swKnob.HorizontalAlignment = curBorder ? HorizontalAlignment.Right : HorizontalAlignment.Left;

                // Update live pill preview
                Color pbg = Colors.Transparent;
                Color pbd = Colors.Transparent;
                if (curStyle == "subtle")
                {
                    pbg = isLight ? Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF);
                    pbd = isLight ? Color.FromArgb(0x20, 0x00, 0x00, 0x00) : Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF);
                }
                else if (curStyle == "dark")
                {
                    pbg = Color.FromArgb(0xD8, 0x16, 0x18, 0x20);
                    pbd = Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF);
                }
                else if (curStyle == "light")
                {
                    pbg = Color.FromArgb(0xE8, 0xF8, 0xFA, 0xFC);
                    pbd = Color.FromArgb(0x2A, 0x00, 0x00, 0x00);
                }
                else if (curStyle == "custom")
                {
                    byte a = (byte)Math.Max(0, Math.Min(255, (curOpacity * 255) / 100));
                    pbg = Color.FromArgb(a, hexC.R, hexC.G, hexC.B);
                    pbd = Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF);
                }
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
                Border pb = new Border
                {
                    CornerRadius = new CornerRadius(7), Padding = new Thickness(4, 5, 4, 5),
                    Background = Brushes.Transparent, Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = names[i], FontFamily = Theme.UiFont, FontSize = 10.2, HorizontalAlignment = HorizontalAlignment.Center }
                };
                pb.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                pb.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    curStyle = id;
                    if (id == "custom" && curOpacity < 10) curOpacity = 70;
                    refreshVisuals();
                };
                presetBtns[i] = pb;
                presetGrid.Children.Add(pb);
            }

            for (int i = 0; i < swatches.Length; i++)
            {
                string hex = swatches[i];
                swRings[i].MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                swRings[i].MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    curColor = hex;
                    curStyle = "custom";
                    if (curOpacity < 10) curOpacity = 70;
                    refreshVisuals();
                };
            }

            bool draggingSlider = false;
            Action<MouseEventArgs> updateFromMouse = delegate(MouseEventArgs e)
            {
                double w = slGrid.ActualWidth > 20 ? slGrid.ActualWidth : 344;
                double px = e.GetPosition(slGrid).X;
                int pct = (int)Math.Round(Math.Max(0, Math.Min(1.0, px / w)) * 100);
                if (pct != curOpacity || curStyle != "custom")
                {
                    curOpacity = pct;
                    curStyle = "custom";
                    refreshVisuals();
                }
            };
            slTrack.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true; draggingSlider = true; slTrack.CaptureMouse(); updateFromMouse(e);
            };
            slTrack.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (draggingSlider) updateFromMouse(e);
            };
            slTrack.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (draggingSlider) { draggingSlider = false; slTrack.ReleaseMouseCapture(); updateFromMouse(e); }
            };

            bdRow.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            bdRow.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                curBorder = !curBorder;
                refreshVisuals();
            };

            // Bottom Cancel / Save buttons
            UniformGrid btnRow = new UniformGrid { Columns = 2 };
            Border cancelBtn = MakeWalletBtn(Loc.T("Отмена", "Cancel"), pal, false, new Thickness(0, 7, 0, 7), delegate { dlg.Tag = "cancel"; dlg.Close(); });
            ((TextBlock)cancelBtn.Child).HorizontalAlignment = HorizontalAlignment.Center;
            cancelBtn.Margin = new Thickness(0, 0, 6, 0);
            Border saveBtn = MakeWalletBtn(Loc.T("Сохранить", "Save"), pal, true, new Thickness(0, 7, 0, 7), delegate { dlg.Tag = "save"; dlg.Close(); });
            ((TextBlock)saveBtn.Child).HorizontalAlignment = HorizontalAlignment.Center;
            saveBtn.Margin = new Thickness(6, 0, 0, 0);
            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(saveBtn);
            sp.Children.Add(btnRow);

            outer.Child = sp;
            dlg.Content = outer;
            dlg.Loaded += delegate { refreshVisuals(); };
            dlg.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { dlg.Tag = "cancel"; dlg.Close(); } };
            dlg.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed && !draggingSlider) { try { dlg.DragMove(); } catch { } }
            };
            dlg.ShowDialog();

            if (Convert.ToString(dlg.Tag) == "save")
            {
                cfg.Save();
            }
            else
            {
                cfg.PillStyle = origStyle;
                cfg.PillCustomColor = origColor;
                cfg.PillCustomOpacity = origOpacity;
                cfg.PillShowBorder = origBorder;
                if (onLivePreview != null) onLivePreview();
            }
        }
    }
}
