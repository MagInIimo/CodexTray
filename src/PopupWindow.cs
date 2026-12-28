using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Animation;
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

        private bool _automationTab;
        private Button _limitsNav, _automationNav;
        private Border _limitsPage, _automationPage;
        private ScrollViewer _tabScroll;
        private int _tabResizeGeneration;
        private bool _tabHeightTransitionActive;
        private TextBlock _overviewStatus;

        private Border _rootBorder;
        private Grid _popupRoot;
        private Button _updateBtn;
        private Ellipse _statusDot;
        private TextBlock _statusBadgeText;

        // Card 1: 5h & weekly limits (mirrors TempTray CPU card)
        private TextBlock _planText, _petName;
        private Image _petImage;
        private FrameworkElement _petFallback;
        private Border _petPortrait;
        private CodexPetInfo _currentPet;
        private DateTime _nextPetReadUtc=DateTime.MinValue;
        private bool _petReadPending;
        private TextBlock _pct5Big;
        private TextBlock _resetSubText;
        private Border _bar5Track;
        private Border _bar5Fill;
        private TextBlock _mUsedText;
        private TextBlock _mWeekText;
        private TextBlock _mWeekDateText;
        private StackPanel _usageRowsPanel;
        private TextBlock _usageTotal, _usageCoverage;
        private string _usageRowsKey;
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
        private ScrollViewer _chatScroll;
        private string _lastChatListKey;
        private Border _pillAutoAfterReset;
        private Border _pillOnlyLimit;
        private TextBox _msgBox;
        private ComboBox _messageScope;
        private Button _inheritBtn;
        private Grid _individualScopeRow;
        private Button _commonMode, _individualMode;
        private bool _individualView;
        private CheckBox _creditToggle;
        private TextBlock _creditState;
        private StackPanel _recipientList;
        private ScrollViewer _recipientScroll;
        private int _recipientResizeGeneration;
        private HwndSource _popupNativeSource;
        private bool _recipientNativeAnchorActive,_popupAnchorAtTop;
        private int _recipientAnchorX,_recipientAnchorY,_popupWorkTop=int.MinValue,_popupWorkBottom=int.MaxValue;
        public bool IsRecipientHeightTransitionActive { get { return _recipientNativeAnchorActive; } }
        public event Action RecipientHeightTransitionCompleted;
        private string _editingThreadId;
        private string _scopeChoicesKey, _recipientsKey;
        private bool _syncingEditor, _draftDirty;
        private TextBlock _promptPreview;
        private Button _editPrompt;
        private bool _promptEditorOpen;
        private Border _promptDrawer;
        private TextBox _drawerEditor;
        private TextBlock _drawerWarning;
        private string _drawerTarget,_drawerOriginal;
        private double _primaryWindowLeft,_primaryWindowWidth,_drawerMaxWidth,_drawerMaxHeight;
        private bool _drawerOnLeft,_drawerOverlay,_drawerManualSize;
        private bool? _deferredTheme;
        private bool _deferredLanguage;
        public bool IsPromptEditorOpen { get { return _promptEditorOpen; } }
        public bool IsEditorOpen { get { return _promptEditorOpen; } }
        public double PromptDrawerWidth { get { return _promptDrawer==null?0:_promptDrawer.Width; } }
        public bool PromptDrawerOnLeft { get { return _promptEditorOpen&&_drawerOnLeft; } }
        public bool PromptDrawerOverlay { get { return _promptEditorOpen&&_drawerOverlay; } }

        private sealed class ScopeChoice
        {
            public string Id, Title;
            public override string ToString() { return Title; }
        }
        private TextBox _bufBox;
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
        public event Action FallbackPortraitRequested;
        public event Action ExitRequested;

        public PopupWindow(AppConfig config, bool isLight)
        {
            _config = config;
            _individualView = config.UsePerChatMessages;
            _isLight = isLight;
            _palette = Palette.Create(isLight);

            Width = 408; // Comfortable full-width message composer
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
            SourceInitialized+=delegate
            {
                IntPtr hwnd=new WindowInteropHelper(this).Handle;
                _popupNativeSource=HwndSource.FromHwnd(hwnd);
                if(_popupNativeSource!=null)_popupNativeSource.AddHook(AnchorNativeRecipientResize);
                // Do not stack an OS resize transition on our own animation.
                try { int disable=1;DwmSetWindowAttribute(hwnd,3,ref disable,sizeof(int)); } catch { }
            };
            IsVisibleChanged += delegate { if (IsVisible) { _nextPetReadUtc=DateTime.MinValue; RefreshPetOnPoll(); } else if(_recipientNativeAnchorActive)FinishRecipientResize(true); };
        }

        public void SetTheme(bool isLight)
        {
            if(_promptEditorOpen){_deferredTheme=isLight;return;}
            if(_recipientNativeAnchorActive)FinishRecipientResize(true);
            SaveMessageDraft();
            _isLight = isLight;
            _palette = Palette.Create(isLight);
            _lastChatListKey = null;
            BuildUi();
            UpdateSnapshot(_snapshot);
        }

        public void RebuildForLanguage()
        {
            if(_promptEditorOpen){_deferredLanguage=true;return;}
            if(_recipientNativeAnchorActive)FinishRecipientResize(true);
            SaveMessageDraft();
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
                    _updateBtn.Content = Loc.T("↑ Обновить", "↑ Update", "↑ Оновити");
                    SetTip(_updateBtn, string.Format(Loc.T("Доступна новая версия {0} — нажмите, чтобы скачать и установить автоматически", "New version {0} available — click to download and install automatically", "Доступна нова версія {0}. Натисніть, щоб завантажити та встановити її автоматично"), tag));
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
                    _updateBtn.Content = Loc.T("↑ Обновить", "↑ Update", "↑ Оновити");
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
            if (_logLine != null) { _logLine.Text = _statusLogText; _logLine.ToolTip = _statusLogText; }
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
            Title = Loc.T("CodexTray — панель лимитов", "CodexTray — Limits Panel", "CodexTray — панель лімітів");
            Grid outer = new Grid { Margin = new Thickness(12) };
            _popupRoot=outer;

            _rootBorder = new Border
            {
                Width = 384,
                VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(16),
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
                Text = "CodexTray",
                FontFamily = Theme.DisplayFont,
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.ValueText),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(title, 0);
            header.Children.Add(title);

            // Compact update pill
            _updateBtn = MakeSmallHeaderButton(Loc.T("↑ Обновить", "↑ Update", "↑ Оновити"),
                _isLight ? Color.FromArgb(0x22, 0x02, 0x84, 0xC7) : Color.FromArgb(0x28, 0x38, 0xBD, 0xF8),
                _isLight ? Color.FromArgb(0x55, 0x02, 0x84, 0xC7) : Color.FromArgb(0x58, 0x38, 0xBD, 0xF8),
                _isLight ? Color.FromRgb(0x03, 0x69, 0xA1) : Color.FromRgb(0xE0, 0xF2, 0xFE));
            _updateBtn.Margin = new Thickness(6, 0, 5, 0);
            _updateBtn.Visibility = string.IsNullOrEmpty(_updateTag) ? Visibility.Collapsed : Visibility.Visible;
            if (!string.IsNullOrEmpty(_updateTag))
            {
                SetTip(_updateBtn, string.Format(Loc.T("Доступна новая версия {0} — нажмите, чтобы скачать и установить автоматически", "New version {0} available — click to download and install automatically", "Доступна нова версія {0}. Натисніть, щоб завантажити та встановити її автоматично"), _updateTag));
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
                Text = Loc.T("Онлайн", "Live", "Онлайн"), FontFamily = Theme.UiFont, FontSize = 10.5,
                Foreground = Theme.FreezeBrush(_palette.MutedText), VerticalAlignment = VerticalAlignment.Center
            };
            statusSp.Children.Add(_statusDot);
            statusSp.Children.Add(_statusBadgeText);
            statusPill.Child = statusSp;
            Grid.SetColumn(statusPill, 3);
            header.Children.Add(statusPill);
            main.Children.Add(header);

            // Application navigation, same surface and typography in both views.
            Border navTrack = new Border
            {
                Background=Theme.FreezeBrush(_palette.InputBg), BorderBrush=Theme.FreezeBrush(_palette.CardBorder),
                BorderThickness=new Thickness(1), CornerRadius=new CornerRadius(10), Padding=new Thickness(3),
                Margin=new Thickness(0,0,0,12)
            };
            UniformGrid nav = new UniformGrid { Columns=2 };
            _limitsNav = MakeSegmentButton(Loc.T("Лимиты", "Overview", "Ліміти"),12,new Thickness(8,3,8,3));
            _automationNav = MakeSegmentButton(Loc.T("Автопродолжение", "Auto-continue", "Автопродовження"),12,new Thickness(8,3,8,3));
            _limitsNav.Height=34; _automationNav.Height=34;
            _limitsNav.Click+=delegate { SelectAutomationTab(false); };
            _automationNav.Click+=delegate { SelectAutomationTab(true); };
            nav.Children.Add(_limitsNav); nav.Children.Add(_automationNav); navTrack.Child=nav; main.Children.Add(navTrack);

            StackPanel overview=new StackPanel();
            Border limCard=BuildLimitsCard(); limCard.Margin=new Thickness(0,0,0,10); overview.Children.Add(limCard);
            Border usageCard=BuildChatUsageCard(); usageCard.Margin=new Thickness(0,0,0,10); overview.Children.Add(usageCard);
            Border summaryCard=BuildCardContainer();
            Grid summary=new Grid(); summary.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star) }); summary.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
            StackPanel summaryLabels=new StackPanel();
            TextBlock heading=new TextBlock { Text=Loc.T("Автопродолжение","Automation","Автопродовження"),
                FontFamily=Theme.UiFont, FontSize=13, FontWeight=FontWeights.SemiBold, Foreground=Theme.FreezeBrush(_palette.ValueText) };
            summaryLabels.Children.Add(heading);
            _overviewStatus=MakeMetricText(""); _overviewStatus.TextWrapping=TextWrapping.Wrap; _overviewStatus.Margin=new Thickness(0,4,0,0);
            summaryLabels.Children.Add(_overviewStatus); summary.Children.Add(summaryLabels);
            Button manage=MakeActionButton(Loc.T("Настроить  ›","Manage  ›","Налаштувати  ›"),false);
            manage.Padding=new Thickness(10,0,10,0);manage.Margin=new Thickness(8,0,0,0);manage.VerticalAlignment=VerticalAlignment.Center;
            manage.Click+=delegate { SelectAutomationTab(true); };Grid.SetColumn(manage,1);summary.Children.Add(manage);
            summaryCard.Child=summary; overview.Children.Add(summaryCard);
            _limitsPage=new Border { Child=overview };
            _automationPage=BuildAutoContinueCard();

            // Header/navigation and quick settings stay fixed. Only the current panel scrolls.
            StackPanel pages=new StackPanel();pages.Children.Add(_limitsPage);pages.Children.Add(_automationPage);
            _tabScroll=new ScrollViewer { Content=pages, MaxHeight=Math.Max(200,SystemParameters.WorkArea.Height-220),
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Resources=BuildThinScrollbarResources() };
            main.Children.Add(_tabScroll);
            Border divider=new Border { Height=1, Background=Theme.FreezeBrush(_palette.CardBorder), Margin=new Thickness(0,12,0,10) };
            main.Children.Add(divider);
            main.Children.Add(BuildFooter());
            _rootBorder.Child=main;
            ApplyNavigation();
            outer.Children.Add(_rootBorder);
            Content = outer;
        }

        public void SelectAutomationTab(bool automation)
        {
            if (_automationTab==automation) return;
            // Capture the last actually arranged height, not the previous animation's
            // destination. Keep the same native edge when switching/reversing mid-flight.
            double previousHeight=_tabScroll==null?0:_tabScroll.ActualHeight;
            bool animate=_tabScroll!=null&&IsVisible&&!IsPromptEditorOpen&&previousHeight>=1&&
                _tabScroll.ActualWidth>=20&&StartNativeRecipientAnchor();
            ResetRecipientAnimation();
            ResetTabAnimation();
            if(animate)
            {
                _tabHeightTransitionActive=true;
                _tabScroll.Height=Math.Min(previousHeight,_tabScroll.MaxHeight);
                _tabScroll.VerticalScrollBarVisibility=ScrollBarVisibility.Hidden;
            }
            SaveMessageDraft();
            _automationTab=automation;
            ApplyNavigation();
            if (_tabScroll!=null)
            {
                _tabScroll.ScrollToTop();
                // Invalidate the entire panel chain when switching between layouts
                // so SizeToContent and off-screen preview measurements both refresh.
                DependencyObject ancestor=_tabScroll;
                while (ancestor!=null)
                {
                    UIElement element=ancestor as UIElement;
                    if(element!=null) element.InvalidateMeasure();
                    ancestor=VisualTreeHelper.GetParent(ancestor);
                }
            }
            if(animate)ReflowTabHeight(previousHeight);
            else FinishRecipientResize(true);
            if (LayoutChanged!=null) LayoutChanged();
        }

        private void ApplyNavigation()
        {
            if (_limitsPage==null || _automationPage==null) return;
            _limitsPage.Visibility=_automationTab?Visibility.Collapsed:Visibility.Visible;
            _automationPage.Visibility=_automationTab?Visibility.Visible:Visibility.Collapsed;
            SetSegActive(_limitsNav,!_automationTab); SetSegActive(_automationNav,_automationTab);
            Button selected=_automationTab?_automationNav:_limitsNav;
            selected.Background=Theme.FreezeBrush(_isLight?Color.FromArgb(0x20,0x02,0x84,0xC7):Color.FromArgb(0x25,0x38,0xBD,0xF8));
            selected.BorderBrush=Theme.FreezeBrush(Color.FromArgb(0x48,0x38,0xBD,0xF8));
        }

        private Border BuildCardContainer()
        {
            return new Border
            {
                CornerRadius = new CornerRadius(12),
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

            _petPortrait=new Border { Width=44,Height=44,CornerRadius=new CornerRadius(10),Margin=new Thickness(0,0,10,0),
                Background=Theme.FreezeBrush(_palette.CardAltBg),BorderThickness=new Thickness(1),BorderBrush=Theme.FreezeBrush(_palette.CardBorder),
                VerticalAlignment=VerticalAlignment.Center,ClipToBounds=true };
            _petPortrait.MouseLeftButtonUp += delegate(object sender,MouseButtonEventArgs e)
            {
                if(_config.MemoryOnly || (_currentPet!=null && _currentPet.Icon!=null && !_currentPet.IsCustomImage)) return;
                e.Handled=true;
                if(FallbackPortraitRequested!=null) FallbackPortraitRequested();
            };
            Grid portraitLayers=new Grid();
            _petFallback=Theme.CreateCodexIcon(23,Color.FromRgb(0x38,0xBD,0xF8),Color.FromRgb(0x0F,0x17,0x2A));
            _petFallback.HorizontalAlignment=HorizontalAlignment.Center;_petFallback.VerticalAlignment=VerticalAlignment.Center;
            portraitLayers.Children.Add(_petFallback);
            _petImage=new Image { Width=40,Height=40,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center,Visibility=Visibility.Collapsed };
            // Codex sprites may be pixel art; retain their clean edges at compact sizes.
            RenderOptions.SetBitmapScalingMode(_petImage,BitmapScalingMode.NearestNeighbor);
            portraitLayers.Children.Add(_petImage);_petPortrait.Child=portraitLayers;
            Grid.SetColumn(_petPortrait,0);top.Children.Add(_petPortrait);

            StackPanel nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            nameStack.Children.Add(new TextBlock
            {
                Text = Loc.T("5-ЧАСОВОЙ ЛИМИТ", "5-HOUR LIMIT"),
                FontFamily = Theme.UiFont, FontSize = 10.3, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.LabelText)
            });
            _planText = new TextBlock
            {
                Text = Loc.T("План Plus", "Plus plan"),
                FontFamily = Theme.UiFont, FontSize = 12.0, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.ValueText)
            };
            nameStack.Children.Add(_planText);
            _petName=new TextBlock { FontFamily=Theme.UiFont,FontSize=11.2,FontWeight=FontWeights.SemiBold,
                Foreground=Theme.FreezeBrush(_palette.Accent),TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,2,0,0),
                Visibility=Visibility.Collapsed };
            nameStack.Children.Add(_petName);
            ApplyPetVisual();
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
            _mWeekText = MakeMetricText(Loc.T("Нед. расход —%", "Week used —%", "Тижд. витрати —%"));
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

            // Subtle weekly bar row
            Grid wRow = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            wRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            wRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            wRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _weekBarLeft = MakeMetricText(Loc.T("Недельный расход", "Week used", "Тижневі витрати"));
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

        // A preview can explicitly supply a safe synthetic pet. Ordinary off-screen
        // rendering never reads the user's local settings.
        public void SetPetPreview(CodexPetInfo pet)
        {
            _currentPet=pet;
            ApplyPetVisual();
        }

        private void ApplyPetVisual()
        {
            if (_petImage==null || _petName==null || _petPortrait==null || _petFallback==null) return;
            bool art=_currentPet!=null && _currentPet.Icon!=null;
            bool name=_currentPet!=null && !string.IsNullOrWhiteSpace(_currentPet.Name);
            _petImage.Source=art?_currentPet.Icon:null;
            _petImage.Visibility=art?Visibility.Visible:Visibility.Collapsed;
            bool custom=art && _currentPet.IsCustomImage;
            RenderOptions.SetBitmapScalingMode(_petImage,custom?BitmapScalingMode.HighQuality:BitmapScalingMode.NearestNeighbor);
            _petFallback.Visibility=art?Visibility.Collapsed:Visibility.Visible;
            _petName.Text=name?_currentPet.Name:"";
            _petName.Visibility=name?Visibility.Visible:Visibility.Collapsed;
            bool canChoose=(!art || custom) && !_config.MemoryOnly;
            _petPortrait.Cursor=canChoose?Cursors.Hand:Cursors.Arrow;
            SetTip(_petPortrait,canChoose?Loc.T("Выбрать картинку без питомца","Choose image without a pet","Вибрати зображення без улюбленця"):name?_currentPet.Name:Loc.T("Текущий питомец не определён; значок Codex","No active pet detected; Codex icon","Активного улюбленця не визначено; значок Codex"));
        }

        private void RefreshPetOnPoll()
        {
            if(_config.MemoryOnly || !IsVisible || _petReadPending || DateTime.UtcNow<_nextPetReadUtc) return;
            _petReadPending=true;
            _nextPetReadUtc=DateTime.UtcNow.AddSeconds(5);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                CodexPetInfo pet=null;
                try { pet=CustomPortrait.WithFallback(CodexPet.GetCurrent()); } catch { }
                if(Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _petReadPending=false;
                    if (object.ReferenceEquals(_currentPet,pet)) return;
                    _currentPet=pet; ApplyPetVisual();
                }));
            });
        }

        private Border BuildChatUsageCard()
        {
            Border card=BuildCardContainer();
            StackPanel body=new StackPanel();
            Grid header=new Grid { Margin=new Thickness(0,0,0,4) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
            StackPanel heading=new StackPanel();
            heading.Children.Add(new TextBlock
            {
                Text=Loc.T("Расход по чатам","Usage by chat","Витрати за чатами"),
                FontFamily=Theme.UiFont,Foreground=Theme.FreezeBrush(_palette.ValueText),FontSize=14,FontWeight=FontWeights.SemiBold
            });
            heading.Children.Add(new TextBlock
            {
                Text=Loc.T("Доля наблюдаемых токенов за день","Daily share of observed tokens","Частка зафіксованих токенів за день"),
                FontFamily=Theme.UiFont,Foreground=Theme.FreezeBrush(_palette.MutedText),FontSize=10.4,Margin=new Thickness(0,3,0,0)
            });
            header.Children.Add(heading);
            _usageTotal=new TextBlock { FontFamily=Theme.DisplayFont,FontSize=17,FontWeight=FontWeights.SemiBold,
                Foreground=Theme.FreezeBrush(_palette.Accent),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right };
            Grid.SetColumn(_usageTotal,1);header.Children.Add(_usageTotal);
            body.Children.Add(header);
            SetTip(header,Loc.T("Доли рассчитаны по токенам в локальных журналах Codex за календарный день по местному времени. Это не доли лимита аккаунта: удалённые чаты, другие устройства и модельные коэффициенты могут не учитываться.",
                "Shares use tokens observed in local Codex logs during the local calendar day. They are not percentages of account quota: deleted chats, other devices and model weighting may be missing.",
                "Частки розраховано за токенами в локальних журналах Codex за календарний день за місцевим часом. Це не відсотки ліміту облікового запису: видалені чати, інші пристрої та коефіцієнти моделей можуть не враховуватися."));
            _usageRowsPanel=new StackPanel();
            body.Children.Add(new ScrollViewer { Content=_usageRowsPanel,MaxHeight=190,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Resources=BuildThinScrollbarResources(),Margin=new Thickness(0,5,0,4) });
            _usageCoverage=MakeMetricText("");_usageCoverage.TextWrapping=TextWrapping.Wrap;_usageCoverage.FontSize=10;
            _usageCoverage.Margin=new Thickness(0,5,0,0);
            body.Children.Add(_usageCoverage);card.Child=body;_usageRowsKey=null;
            return card;
        }

        private static string CompactTokens(long tokens)
        {
            if(tokens>=1000000000L) return (tokens/1000000000.0).ToString("0.#")+"B";
            if(tokens>=1000000L) return (tokens/1000000.0).ToString("0.#")+"M";
            if(tokens>=1000L) return (tokens/1000.0).ToString("0.#")+"K";
            return tokens.ToString("N0");
        }

        private void UpdateChatUsage()
        {
            if(_usageRowsPanel==null) return;
            var rows=_snapshot.ChatUsageRows;
            long total=_snapshot.TotalObservedTokens;
            long start=Convert.ToInt64(_snapshot.ChatUsageStartEpoch),end=Convert.ToInt64(_snapshot.ChatUsageEndEpoch);
            _usageTotal.Text=total>0 ? CompactTokens(total)+" "+Loc.T("ток.","tok","ток.") : "—";
            string period=Loc.T("Дата не подтверждена","Date unverified","Дату не підтверджено");
            if(start>0 && end>start)
            {
                DateTime day=CodexMonitor.EpochToLocal(start).Date;
                bool today=day==DateTime.Today;
                string date=day.ToString(Loc.LanguageCode=="en"?(today?"MM/dd":"MM/dd/yyyy"):(today?"dd.MM":"dd.MM.yyyy"));
                period=today?Loc.T("Сегодня, ","Today, ","Сьогодні, ")+date:date;
            }
            _usageCoverage.Text=period+" · "+
                (_snapshot.ChatUsagePartial?Loc.T("Данные неполные","Partial data","Неповні дані"):Loc.T("Локальные журналы","Local logs","Локальні журнали"))+
                (rows!=null && rows.Count>0?" · "+rows.Count+" "+Loc.T("чатов","chats","чатів"):"");
            var key=new System.Text.StringBuilder(Loc.LanguageCode);
            if(rows!=null) foreach(ChatUsageRow row in rows)
                key.Append(row.ThreadId).Append('|').Append(row.Title).Append('|').Append(row.Project).Append('|').Append(row.Tokens).Append('|').Append(row.SharePct.ToString("R")).Append(';');
            string next=key.ToString();if(next==_usageRowsKey)return;_usageRowsKey=next;
            _usageRowsPanel.Children.Clear();
            if(rows==null || rows.Count==0)
            {
                TextBlock noData=MakeMetricText(Loc.T("Нет наблюдаемых токенов за день","No observed tokens for this day","Немає зафіксованих токенів за день"));
                noData.Margin=new Thickness(0,7,0,7);noData.TextWrapping=TextWrapping.Wrap;
                _usageRowsPanel.Children.Add(noData);return;
            }
            foreach(ChatUsageRow row in rows)
            {
                double share=Math.Min(100.0,Math.Max(0.0,row.SharePct));
                Border tile=new Border { Background=Theme.FreezeBrush(_palette.CardAltBg),CornerRadius=new CornerRadius(8),
                    Padding=new Thickness(9,7,9,7),Margin=new Thickness(0,0,0,5),BorderBrush=Theme.FreezeBrush(_palette.CardBorder),BorderThickness=new Thickness(1) };
                StackPanel content=new StackPanel();
                Grid titleRow=new Grid();
                titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star) });
                titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
                string title=string.IsNullOrWhiteSpace(row.Title)?Loc.T("Без названия","Untitled chat","Без назви"):row.Title;
                TextBlock name=new TextBlock { Text=title,FontFamily=Theme.UiFont,FontSize=11.8,FontWeight=FontWeights.SemiBold,
                    Foreground=Theme.FreezeBrush(_palette.ValueText),TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,0,10,0) };
                titleRow.Children.Add(name);
                string pctText=share>0 && share<0.1?"<0.1%":share.ToString("0.#")+"%";
                TextBlock pct=new TextBlock { Text=pctText,FontFamily=Theme.UiFont,FontSize=12,FontWeight=FontWeights.SemiBold,
                    Foreground=Theme.FreezeBrush(_palette.Accent),HorizontalAlignment=HorizontalAlignment.Right };
                Grid.SetColumn(pct,1);titleRow.Children.Add(pct);content.Children.Add(titleRow);
                Grid sub=new Grid { Margin=new Thickness(0,2,0,6) };
                sub.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star) });
                sub.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
                TextBlock project=MakeMetricText(string.IsNullOrWhiteSpace(row.Project)?Loc.T("Чат","Chat","Чат"):row.Project);
                project.TextTrimming=TextTrimming.CharacterEllipsis;project.Margin=new Thickness(0,0,8,0);sub.Children.Add(project);
                TextBlock amount=MakeMetricText(CompactTokens(row.Tokens)+" "+Loc.T("ток.","tok","ток.")); Grid.SetColumn(amount,1);sub.Children.Add(amount);content.Children.Add(sub);
                Border track=new Border { Height=4,CornerRadius=new CornerRadius(2), Background=Theme.FreezeBrush(_palette.BarTrack),ClipToBounds=true };
                Grid meter=new Grid();meter.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(share,GridUnitType.Star) });
                meter.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(100-share,GridUnitType.Star) });
                Border fill=new Border { CornerRadius=new CornerRadius(2), Background=Theme.FreezeBrush(_palette.Accent) };
                meter.Children.Add(fill);track.Child=meter;content.Children.Add(track);tile.Child=content;
                SetTip(tile,title+(string.IsNullOrWhiteSpace(row.Project)?"":" · "+row.Project)+"\n"+row.Tokens.ToString("N0")+" "+Loc.T("токенов","tokens","токенів")+" · "+pctText);
                _usageRowsPanel.Children.Add(tile);
            }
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
                FontFamily = Theme.UiFont, FontSize = 10.3, FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.LabelText)
            });
            _selCountSub = new TextBlock
            {
                Text = Loc.T("Выбрано чатов: 0", "Selected: 0"),
                FontFamily = Theme.UiFont, FontSize = 13, FontWeight = FontWeights.SemiBold,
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
                MaxHeight = 144,
                CanContentScroll = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(0, 0, 0, 8),
                Resources = BuildThinScrollbarResources()
            };
            _chatListPanel = new StackPanel();
            sv.Content = _chatListPanel;_chatScroll=sv;
            _autoBodyPanel.Children.Add(sv);

            // Two sleek compact toggle chips (mirrors TempTray aesthetic)
            UniformGrid toggleGrid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 7) };
            _pillAutoAfterReset = MakeToggleChip(Loc.T("Автоматически", "Automatic", "Автоматично"), _config.AutoEnabled, delegate
            {
                _config.AutoEnabled = !_config.AutoEnabled;
                _config.Save();
                UpdateSnapshot(_snapshot);
                if (SettingsChanged != null) SettingsChanged();
            });
            _pillAutoAfterReset.Margin = new Thickness(0, 0, 3, 0);
            SetTip(_pillAutoAfterReset, Loc.T(
                "Продолжать выбранные свободные чаты, когда есть квота. Режим «Только при лимите» ограничивает отправку сбросом.",
                "Continue selected idle chats when quota is available. Only on limit restricts sending to quota recovery.",
                "Продовжувати вибрані вільні чати, коли є квота. Режим «Лише за ліміту» обмежує надсилання відновленням квоти."));

            _pillOnlyLimit = MakeToggleChip(Loc.T("Только при лимите", "Only on limit"), _config.OnlyOnLimit, delegate
            {
                _config.OnlyOnLimit = !_config.OnlyOnLimit;
                _config.Save();
                UpdateSnapshot(_snapshot);
                if (SettingsChanged != null) SettingsChanged();
            });
            _pillOnlyLimit.Margin = new Thickness(3, 0, 0, 0);
            SetTip(_pillOnlyLimit, Loc.T(
                "Писать только в те чаты, которые реально остановились из-за 5ч лимита (завершённые чаты не трогает)",
                "Only message chats that actually stopped on a 5h usage limit (skips finished chats)"));
            toggleGrid.Children.Add(_pillAutoAfterReset);
            toggleGrid.Children.Add(_pillOnlyLimit);
            _autoBodyPanel.Children.Add(toggleGrid);

            // Billing card: compact, custom switch matching the surface.
            Border creditCard = new Border { CornerRadius = new CornerRadius(8), Background = Theme.FreezeBrush(_palette.CardAltBg),
                BorderBrush = Theme.FreezeBrush(_palette.CardBorder), BorderThickness = new Thickness(1), Padding = new Thickness(9,4,9,4),
                Margin = new Thickness(0,0,0,6) };
            StackPanel creditBody = new StackPanel();
            creditBody.Children.Add(new TextBlock { Text=Loc.T("Кредиты", "Credits", "Кредити"), FontFamily=Theme.UiFont, FontSize=11.5, Foreground=Theme.FreezeBrush(_palette.ValueText) });
            _creditToggle = new CheckBox { Content = creditBody,
                IsChecked = _config.AllowCredits, FontFamily = Theme.UiFont, FontSize = 11.5,
                Foreground = Theme.FreezeBrush(_palette.ValueText), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            ApplyCreditSwitchStyle(_creditToggle);
            SetTip(_creditToggle, Loc.T("С выключенными кредитами продолжение за них запрещено. Если авто включено и Codex подтвердил исчерпание включённого лимита, приложение попытается остановить подтверждённые активные задачи в выбранных чатах. Это не ограничение счёта или других приложений, и отсутствие расхода не гарантируется.",
                "With credits off, credit-funded continuations are blocked. If automation is enabled and Codex confirms that included quota is exhausted, this app attempts to interrupt verified active turns in selected chats. It is not an account-wide or other-app spending cap and cannot guarantee zero spending.",
                "Якщо кредити вимкнено, продовження за них заблоковано. Якщо авто увімкнено й Codex підтвердив вичерпання включеного ліміту, застосунок спробує зупинити підтверджені активні завдання у вибраних чатах. Це не обмеження всього рахунку чи інших застосунків і не гарантія відсутності витрат."));
            _creditToggle.Click += delegate { _config.AllowCredits = _creditToggle.IsChecked == true; _config.Save(); UpdateSnapshot(_snapshot); if (SettingsChanged != null) SettingsChanged(); };
            _creditState = MakeMetricText("");
            _creditState.Margin = new Thickness(0,1,0,0);
            _creditState.TextWrapping = TextWrapping.Wrap;
            creditBody.Children.Add(_creditState); creditCard.Child=_creditToggle; _autoBodyPanel.Children.Add(creditCard);

            TextBlock recipientsTitle = MakeMetricText(Loc.T("КУДА ОТПРАВИТСЯ", "RESET RECIPIENTS", "КУДИ НАДІШЛЕТЬСЯ"));
            recipientsTitle.FontWeight = FontWeights.SemiBold;
            _autoBodyPanel.Children.Add(recipientsTitle);
            _recipientList = new StackPanel();
            _recipientScroll=new ScrollViewer { Content=_recipientList,MaxHeight=82,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Resources=BuildThinScrollbarResources() };
            _autoBodyPanel.Children.Add(new Border { Background=Theme.FreezeBrush(_palette.CardAltBg), CornerRadius=new CornerRadius(7), Padding=new Thickness(9,5,9,5),
                Margin=new Thickness(0,4,0,9), Child=_recipientScroll });

            TextBlock editorTitle = MakeMetricText(Loc.T("СООБЩЕНИЕ ДЛЯ ПРОДОЛЖЕНИЯ", "CONTINUATION PROMPT", "ПОВІДОМЛЕННЯ ДЛЯ ПРОДОВЖЕННЯ"));
            editorTitle.FontWeight=FontWeights.SemiBold; editorTitle.Margin=new Thickness(0,0,0,4); _autoBodyPanel.Children.Add(editorTitle);

            Border promptModeTrack=MakeSegmentTrack(); promptModeTrack.Margin=new Thickness(0,0,0,5);
            UniformGrid promptModes=new UniformGrid { Columns=2 };
            _commonMode=MakeSegmentButton(Loc.T("Общий","Shared","Спільний"),11.5,new Thickness(5,2,5,2));
            _individualMode=MakeSegmentButton(Loc.T("Для каждого","Per chat","Для кожного"),11.5,new Thickness(5,2,5,2));
            _commonMode.Click+=delegate { SetMessageMode(false); }; _individualMode.Click+=delegate { SetMessageMode(true); };
            SetTip(_commonMode,Loc.T("Использовать общий текст; отдельные тексты сохраняются, но не отправляются в этом режиме.","Use a shared message; individual drafts stay saved but are not sent in this mode.","Використовувати спільний текст; окремі чернетки зберігаються, але не надсилаються в цьому режимі."));
            promptModes.Children.Add(_commonMode);promptModes.Children.Add(_individualMode);promptModeTrack.Child=promptModes;_autoBodyPanel.Children.Add(promptModeTrack);
            Grid scopeRow = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            scopeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            scopeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _scopeChoicesKey = null; _recipientsKey = null; _draftDirty = false;
            _messageScope = new ComboBox
            {
                Height = 34, FontFamily = Theme.UiFont, FontSize = 11,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, MaxDropDownHeight = 220
            };
            ApplyScopeStyle(_messageScope);
            SetTip(_messageScope, Loc.T("Редактировать общий текст или текст отдельного чата", "Edit the shared text or a specific chat's text", "Редагувати спільний текст або текст окремого чату"));
            System.Windows.Automation.AutomationProperties.SetName(_messageScope,
                Loc.T("Для какого чата", "Message scope", "Для якого чату"));
            _messageScope.SelectionChanged += delegate
            {
                if (_syncingEditor) return;
                ScopeChoice choice = _messageScope.SelectedItem as ScopeChoice;
                if (choice == null) return;
                SaveMessageDraft();
                _editingThreadId = choice.Id;
                RefreshMessagePreview();
            };
            scopeRow.Children.Add(_messageScope);
            _inheritBtn = MakeActionButton(Loc.T("Сбросить", "Reset", "Скинути"),false);
            _inheritBtn.Height=34;_inheritBtn.Width=88;_inheritBtn.Margin = new Thickness(5, 0, 0, 0);
            ToolTipService.SetShowOnDisabled(_inheritBtn,true);
            SetTip(_inheritBtn, Loc.T("Убрать отдельный текст: при следующей отправке будет «продолжи»", "Remove this prompt: the next message will be “continue”", "Прибрати окремий текст: наступним повідомленням буде «продовжуй»"));
            _inheritBtn.Click += delegate
            {
                if (_editingThreadId == null) return;
                _draftDirty = false; _config.SetThreadMessage(_editingThreadId, null); _config.Save();
                RefreshMessagePreview();
            };
            Grid.SetColumn(_inheritBtn, 1); scopeRow.Children.Add(_inheritBtn);
            _individualScopeRow=scopeRow; _autoBodyPanel.Children.Add(scopeRow); ApplyMessageModeVisual();

            // The main panel shows just the effective prompt and one Edit button.
            // Full multiline content lives in the owned, resizable prompt window.
            _msgBox=MakeTextBox(_config.GetCommonMessage());
            _msgBox.AcceptsReturn=true;_msgBox.AcceptsTab=true;_msgBox.Visibility=Visibility.Collapsed;
            _msgBox.TextChanged+=delegate { if(!_syncingEditor)_draftDirty=true;UpdateEditorCount(); };
            Grid promptRow=new Grid { Margin=new Thickness(0,0,0,9) };
            promptRow.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star) });
            promptRow.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
            _promptPreview=new TextBlock { FontFamily=Theme.UiFont,FontSize=11.5,Foreground=Theme.FreezeBrush(_palette.ValueText),
                TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,RenderTransform=new TranslateTransform(0,-1) };
            Border promptDisplay=new Border { Background=Theme.FreezeBrush(_palette.InputBg),BorderBrush=Theme.FreezeBrush(_palette.CardBorder),
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(7),Padding=new Thickness(10,6,9,6),Child=_promptPreview,Margin=new Thickness(0,0,5,0) };
            promptRow.Children.Add(promptDisplay);
            _editPrompt=MakeActionButton(Loc.T("Изменить  ›","Edit  ›","Змінити  ›"),false);
            _editPrompt.Padding=new Thickness(8,0,8,0);_editPrompt.Height=34;_editPrompt.Width=88;
            SetTip(_editPrompt,Loc.T("Открыть редактор сообщения","Open the prompt editor","Відкрити редактор повідомлення"));
            _editPrompt.Click+=delegate { OpenPromptEditor(); };
            Grid.SetColumn(_editPrompt,1);promptRow.Children.Add(_editPrompt);
            _autoBodyPanel.Children.Add(promptRow);
            UpdateEditorCount();
            Grid msgRow=new Grid { Margin=new Thickness(0,0,0,7) };
            msgRow.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star) });
            msgRow.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(64) });

            TextBlock dLbl = new TextBlock
            {
                Text = Loc.T("Задержка после сброса, сек","Delay after reset, sec","Затримка після скидання, с"), FontFamily = Theme.UiFont, FontSize = 10.5,
                Foreground = Theme.FreezeBrush(_palette.MutedText), VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };
            SetTip(dLbl, Loc.T("Сколько секунд подождать после времени сброса перед отправкой (от 5 до 600 с)", "Seconds to wait after the reset timestamp before sending (5–600 s)"));
            Grid.SetColumn(dLbl, 0);
            msgRow.Children.Add(dLbl);

            _bufBox = MakeTextBox(_config.BufferSec.ToString());
            _bufBox.TextAlignment = TextAlignment.Center;
            _bufBox.LostFocus += delegate { SaveInputs(); };
            Border bufWrap = WrapInput(_bufBox);
            SetTip(bufWrap, Loc.T("Запас в секундах после сброса, чтобы лимит точно обновился на сервере", "Extra buffer in seconds after reset so the limit is definitely cleared"));
            Grid.SetColumn(bufWrap, 1);
            msgRow.Children.Add(bufWrap);
            _autoBodyPanel.Children.Add(msgRow);

            Grid actRow = new Grid();
            _sendNowBtn = MakeActionButton(Loc.T("▶  Продолжить", "▶  Continue now"), false);
            _sendNowBtn.Height = 30;
            _sendNowBtn.Background = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x20, 0x02, 0x84, 0xC7) : Color.FromArgb(0x28, 0x38, 0xBD, 0xF8));
            _sendNowBtn.BorderBrush = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x55, 0x02, 0x84, 0xC7) : Color.FromArgb(0x58, 0x38, 0xBD, 0xF8));
            _sendNowBtn.Foreground = Theme.FreezeBrush(_isLight ? Color.FromRgb(0x03, 0x69, 0xA1) : Color.FromRgb(0xE0, 0xF2, 0xFE));
            SetTip(_sendNowBtn, Loc.T("Проверить выбранные чаты и отправить в доступные. Ограничения на кредиты действуют и здесь.", "Check selected chats and send to eligible ones. Credit restrictions still apply.", "Перевірити вибрані чати й надіслати в доступні. Обмеження на кредити діють і тут."));
            _sendNowBtn.Click += delegate { SaveInputs(); if (ContinueNowRequested != null) ContinueNowRequested(); };
            actRow.Children.Add(_sendNowBtn);
            _autoBodyPanel.Children.Add(actRow);

            _logLine = new TextBlock
            {
                Text = string.IsNullOrEmpty(_statusLogText)
                    ? Loc.T("Готов к отправке", "Ready to send", "Готовий до надсилання")
                    : _statusLogText,
                FontFamily = Theme.UiFont, FontSize = 9.8,
                Foreground = Theme.FreezeBrush(_palette.MutedText),
                TextWrapping = TextWrapping.Wrap, ToolTip = _statusLogText,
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
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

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
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment=HorizontalAlignment.Center,
                VerticalContentAlignment=VerticalAlignment.Center, Tag = "off"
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
            cp.SetValue(UIElement.RenderTransformProperty, new TranslateTransform(0,-1));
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
                Height = 32, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment=HorizontalAlignment.Center, VerticalContentAlignment=VerticalAlignment.Center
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
            cp.SetValue(UIElement.RenderTransformProperty, new TranslateTransform(0,-1));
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

        private void SetMessageMode(bool perChat)
        {
            if (_individualView==perChat) return;
            SaveMessageDraft();
            _individualView=perChat;
            _config.UsePerChatMessages=perChat;
            _config.Save();
            _editingThreadId=null;
            _scopeChoicesKey=null;
            ApplyMessageModeVisual();
            RefreshMessagePreview();
        }

        private void ApplyMessageModeVisual()
        {
            if (_individualScopeRow!=null) _individualScopeRow.Visibility=_individualView?Visibility.Visible:Visibility.Collapsed;
            SetSegActive(_commonMode,!_individualView);SetSegActive(_individualMode,_individualView);
        }

        private void UpdateEditorCount()
        {
            if (_promptPreview==null || _msgBox==null) return;
            string full=_msgBox.Text??"";
            string compact=full.Replace("\r"," ").Replace("\n"," ").Replace("\t"," ");
            _promptPreview.Text=string.IsNullOrWhiteSpace(compact)?Loc.T("Нет текста","No prompt","Немає тексту"):compact;
            if(_editPrompt!=null) _editPrompt.IsEnabled=!_individualView || _editingThreadId!=null;
            SetTip(_promptPreview,full.Length.ToString()+Loc.T(" символов"," characters"," символів"));
        }

        private FrameworkElement CreatePromptEditor(string initial,string scope,out TextBox editor,out Button done,out Button cancel)
        {
            Grid grid=new Grid { Margin=new Thickness(16),Background=Theme.FreezeBrush(_palette.PopupBg) };
            grid.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height=new GridLength(1,GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
            StackPanel heading=new StackPanel { Margin=new Thickness(0,0,0,12) };
            heading.Children.Add(new TextBlock { Text=Loc.T("Сообщение для продолжения","Continuation prompt","Повідомлення для продовження"),
                FontFamily=Theme.DisplayFont,FontSize=18,FontWeight=FontWeights.SemiBold,Foreground=Theme.FreezeBrush(_palette.ValueText) });
            heading.Children.Add(new TextBlock { Text=scope,FontFamily=Theme.UiFont,FontSize=11.5,Foreground=Theme.FreezeBrush(_palette.MutedText),
                TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,4,0,0) });
            grid.Children.Add(heading);
            editor=MakeTextBox(initial);editor.AcceptsReturn=true;editor.AcceptsTab=true;editor.TextWrapping=TextWrapping.Wrap;
            editor.FontSize=13.0;editor.VerticalContentAlignment=VerticalAlignment.Top;editor.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            editor.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
            editor.Resources=BuildThinScrollbarResources();
            Border input=WrapInput(editor);input.Padding=new Thickness(10);input.CornerRadius=new CornerRadius(10);
            Grid.SetRow(input,1);grid.Children.Add(input);
            Grid footer=new Grid { Margin=new Thickness(0,12,0,0) };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
            TextBlock count=MakeMetricText(""); count.VerticalAlignment=VerticalAlignment.Center;
            TextBox edit=editor;
            Action countUpdate=delegate
            {
                count.Text=edit.Text.Length+Loc.T(" символов"," characters"," символів");
                count.Foreground=Theme.FreezeBrush(edit.Text.Length>12000?Color.FromRgb(0xFB,0xBF,0x24):_palette.LabelText);
                SetTip(count,edit.Text.Length>12000?Loc.T("Windows может не принять очень длинную команду; текст не будет обрезан.","Windows may reject a very long command; text will not be truncated.","Windows може не прийняти дуже довгу команду; текст не буде обрізано."):Loc.T("Enter добавляет новую строку","Enter inserts a newline","Enter додає новий рядок"));
            };
            editor.TextChanged+=delegate { countUpdate(); };countUpdate();footer.Children.Add(count);
            cancel=MakeActionButton(Loc.T("Отмена","Cancel","Скасувати"),false);cancel.Width=94;cancel.Margin=new Thickness(0,0,6,0);
            Grid.SetColumn(cancel,1);footer.Children.Add(cancel);
            done=MakeActionButton(Loc.T("Готово","Done","Готово"),false);done.Width=108;
            done.Background=Theme.FreezeBrush(_isLight?Color.FromArgb(0x32,0x02,0x84,0xC7):Color.FromArgb(0x38,0x38,0xBD,0xF8));
            done.BorderBrush=Theme.FreezeBrush(Color.FromArgb(0x77,0x38,0xBD,0xF8));
            Grid.SetColumn(done,2);footer.Children.Add(done);Grid.SetRow(footer,2);grid.Children.Add(footer);
            return new Border { Child=grid };
        }

        public FrameworkElement BuildPromptEditorPreview()
        {
            TextBox editor;Button done,cancel;
            ScopeChoice choice=_messageScope==null?null:_messageScope.SelectedItem as ScopeChoice;
            string scope=_individualView && _editingThreadId!=null
                ? Loc.T("Чат: ","Chat: ","Чат: ")+(choice!=null?choice.Title:_editingThreadId)
                : Loc.T("Общий текст","Shared prompt","Спільний текст");
            return CreatePromptEditor(_msgBox!=null?_msgBox.Text:"",scope,out editor,out done,out cancel);
        }

        private Rect PromptWorkArea()
        {
            try
            {
                IntPtr hwnd=new System.Windows.Interop.WindowInteropHelper(this).Handle;
                System.Drawing.Rectangle native=System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
                PresentationSource source=PresentationSource.FromVisual(this);
                if(source!=null && source.CompositionTarget!=null)
                {
                    Matrix m=source.CompositionTarget.TransformFromDevice;
                    Point a=m.Transform(new Point(native.Left,native.Top)), b=m.Transform(new Point(native.Right,native.Bottom));
                    return new Rect(a,b);
                }
            }
            catch { }
            return SystemParameters.WorkArea;
        }

        internal static Rect PlacePromptDrawer(Rect work,Rect panel,double width,double height,out bool onLeft,out bool overlay,out double autoMaxHeight)
        {
            const double gap=10;
            double right=Math.Max(0,work.Right-panel.Right-gap),left=Math.Max(0,panel.Left-work.Left-gap);
            double minSide=Math.Min(330,width);
            overlay=right<minSide&&left<minSide;
            onLeft=!overlay&&right<minSide;
            width=Math.Min(width,overlay?panel.Width:onLeft?left:right);
            double top=Math.Max(panel.Top,work.Top);
            autoMaxHeight=Math.Max(1,Math.Min(510,work.Bottom-top));
            if(overlay)autoMaxHeight=Math.Min(autoMaxHeight,Math.Max(1,panel.Height));
            return new Rect(overlay?panel.Left:onLeft?panel.Left-width-gap:panel.Right+gap,top,width,Math.Min(height,autoMaxHeight));
        }

        private double PromptHeight(string text,double width)
        {
            int columns=Math.Max(30,(int)((width-65)/7.0)), lines=0;
            foreach(string line in (text??"").Replace("\r","").Split('\n'))
                lines+=Math.Max(1,(line.Length+columns-1)/columns);
            return Math.Max(230,Math.Min(510,145+lines*21));
        }

        internal void OpenPromptEditor() { OpenPromptDrawer(null); }

        // Off-screen release rendering uses the very same drawer and never creates another Window.
        public void OpenPromptEditorPreview(bool onLeft) { OpenPromptDrawer(onLeft); }

        private void OpenPromptDrawer(bool? previewLeft)
        {
            if(_promptEditorOpen||(_individualView&&string.IsNullOrEmpty(_editingThreadId)))return;
            // Finish a short list transition before locking the primary panel in place.
            if(IsVisible&&_recipientScroll!=null&&(_recipientNativeAnchorActive||!double.IsNaN(_recipientScroll.Height)))
            {
                FinishRecipientResize(true);UpdateLayout();
            }
            SaveMessageDraft();
            _drawerTarget=_individualView?_editingThreadId:null;
            _drawerOriginal=_drawerTarget==null?_config.GetCommonMessage():_config.GetMessageForThread(_drawerTarget);
            string scope=Loc.T("Общий текст","Shared prompt","Спільний текст");
            if(_drawerTarget!=null)
            {
                ScopeChoice choice=_messageScope.SelectedItem as ScopeChoice;
                scope=Loc.T("Чат: ","Chat: ","Чат: ")+(choice!=null?choice.Title:_drawerTarget);
            }
            Rect work=PromptWorkArea();
            work=new Rect(work.Left+12,work.Top+12,Math.Max(1,work.Width-24),Math.Max(1,work.Height-24));
            Point panelOrigin=new Point(12,12);
            if(_rootBorder.ActualWidth>0)panelOrigin=_rootBorder.TranslatePoint(new Point(0,0),this);
            double width=_drawerOriginal.Length>500?650:_drawerOriginal.Length>180?540:440;
            double left=double.IsNaN(Left)?work.Left:Left;
            double top=double.IsNaN(Top)?work.Top:Top;
            Rect panel=new Rect(left+panelOrigin.X,top+panelOrigin.Y,384,Math.Max(230,_rootBorder.ActualHeight));
            if(previewLeft.HasValue)
            {
                work=new Rect(0,0,1800,1200);
                panel=new Rect(previewLeft.Value?1350:12,12,384,760);
            }
            double autoMax;
            Rect placement=PlacePromptDrawer(work,panel,width,PromptHeight(_drawerOriginal,width),out _drawerOnLeft,out _drawerOverlay,out autoMax);
            _drawerMaxWidth=Math.Min(1100,_drawerOverlay?panel.Width:_drawerOnLeft?panel.Left-work.Left-10:work.Right-panel.Right-10);
            _drawerMaxHeight=Math.Max(1,work.Bottom-placement.Top);
            if(_drawerOverlay)_drawerMaxHeight=Math.Min(panel.Height,_drawerMaxHeight);
            _primaryWindowLeft=Left;_primaryWindowWidth=Width;
            _drawerManualSize=false;
            Button done,cancel;
            FrameworkElement content=CreatePromptEditor(_drawerOriginal,scope,out _drawerEditor,out done,out cancel);
            Grid drawerBody=new Grid();
            drawerBody.RowDefinitions.Add(new RowDefinition { Height=new GridLength(1,GridUnitType.Star) });
            drawerBody.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
            drawerBody.Children.Add(content);
            _drawerWarning=MakeMetricText("");
            _drawerWarning.Visibility=Visibility.Collapsed;_drawerWarning.TextWrapping=TextWrapping.Wrap;
            _drawerWarning.Foreground=Theme.FreezeBrush(Color.FromRgb(0xFB,0xBF,0x24));
            _drawerWarning.Margin=new Thickness(16,0,16,12);
            Grid.SetRow(_drawerWarning,1);drawerBody.Children.Add(_drawerWarning);
            Grid shell=new Grid();shell.Children.Add(drawerBody);
            _promptDrawer=new Border { Width=placement.Width,Height=placement.Height,CornerRadius=new CornerRadius(14),
                Background=Theme.FreezeBrush(_palette.PopupBg),BorderBrush=Theme.FreezeBrush(_palette.PopupBorder),BorderThickness=new Thickness(1),
                Child=shell,VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Left,
                Effect=new DropShadowEffect { BlurRadius=18,ShadowDepth=3,Opacity=_isLight?0.22:0.45,Color=Colors.Black } };
            if(!_drawerOverlay)
            {
                Thumb grip=new Thumb { Width=15,Height=15,HorizontalAlignment=_drawerOnLeft?HorizontalAlignment.Left:HorizontalAlignment.Right,
                    VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(3),Cursor=_drawerOnLeft?Cursors.SizeNESW:Cursors.SizeNWSE,
                    Background=Brushes.Transparent };
                var gripTpl=new ControlTemplate(typeof(Thumb));var factory=new FrameworkElementFactory(typeof(Path));
                factory.SetValue(Path.DataProperty,Geometry.Parse(_drawerOnLeft?"M2,2 L12,12 M2,7 L7,12":"M2,12 L12,2 M7,12 L12,7"));
                factory.SetValue(Path.StrokeProperty,Theme.FreezeBrush(_palette.MutedText));factory.SetValue(Path.StrokeThicknessProperty,1.0);
                gripTpl.VisualTree=factory;grip.Template=gripTpl;
                SetTip(grip,Loc.T("Изменить размер","Resize","Змінити розмір"));
                grip.DragDelta+=delegate(object sender,DragDeltaEventArgs e)
                {
                    _drawerManualSize=true;
                    ResizePromptDrawer(_promptDrawer.Width+(_drawerOnLeft?-e.HorizontalChange:e.HorizontalChange),_promptDrawer.Height+e.VerticalChange);
                };
                shell.Children.Add(grip);
            }
            done.Click+=delegate { ClosePromptEditor(true); };
            cancel.Click+=delegate { ClosePromptEditor(false); };
            _drawerEditor.TextChanged+=delegate
            {
                if(!_promptEditorOpen||_drawerManualSize)return;
                double wanted=Math.Min(510,PromptHeight(_drawerEditor.Text,_promptDrawer.Width));
                if(Math.Abs(wanted-_promptDrawer.Height)>22)ResizePromptDrawer(_promptDrawer.Width,wanted);
            };
            _promptEditorOpen=true;
            _rootBorder.IsEnabled=false;
            _popupRoot.ColumnDefinitions.Clear();
            if(!_drawerOverlay)
            {
                _popupRoot.ColumnDefinitions.Add(new ColumnDefinition());
                _popupRoot.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(10) });
                _popupRoot.ColumnDefinitions.Add(new ColumnDefinition());
                Grid.SetColumn(_rootBorder,_drawerOnLeft?2:0);
                Grid.SetColumn(_promptDrawer,_drawerOnLeft?0:2);
            }
            else
            {
                Grid.SetColumn(_rootBorder,0);Grid.SetColumn(_promptDrawer,0);
                _promptDrawer.HorizontalAlignment=HorizontalAlignment.Center;
                Panel.SetZIndex(_promptDrawer,1);
            }
            _popupRoot.Children.Add(_promptDrawer);
            ResizePromptDrawer(placement.Width,PromptHeight(_drawerOriginal,placement.Width));
            if(IsVisible)
            {
                _promptDrawer.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(140)));
                _drawerEditor.Focus();_drawerEditor.CaretIndex=_drawerEditor.Text.Length;
            }
        }

        private void ResizePromptDrawer(double width,double height)
        {
            width=Math.Max(Math.Min(330,_drawerMaxWidth),Math.Min(_drawerMaxWidth,width));
            height=Math.Max(Math.Min(230,_drawerMaxHeight),Math.Min(_drawerMaxHeight,height));
            _promptDrawer.Width=width;_promptDrawer.Height=height;
            if(_drawerOverlay)return;
            _popupRoot.ColumnDefinitions[_drawerOnLeft?0:2].Width=new GridLength(width);
            _popupRoot.ColumnDefinitions[_drawerOnLeft?2:0].Width=new GridLength(384);
            // Only the newly added side changes; the original panel stays at its screen x.
            using(Dispatcher.DisableProcessing())
            {
                Width=_primaryWindowWidth+width+10;
                if(_drawerOnLeft&&!double.IsNaN(_primaryWindowLeft))Left=_primaryWindowLeft-width-10;
            }
        }

        public void ClosePromptEditor(bool save)
        {
            if(!_promptEditorOpen)return;
            if(save)
            {
                ApplyPromptEdit(_config,_drawerTarget,_drawerOriginal,_drawerEditor.Text,true);
                if(!_config.TrySave())
                {
                    _drawerOriginal=_drawerEditor.Text;
                    _drawerWarning.Text=Loc.T("Текст в памяти. Не удалось записать на диск; нажмите «Готово» ещё раз.",
                        "Text remains in memory. Could not save to disk; click Done again.",
                        "Текст у пам’яті. Не вдалося записати на диск; натисніть «Готово» ще раз.");
                    _drawerWarning.Visibility=Visibility.Visible;SetLogLine(_drawerWarning.Text);return;
                }
            }
            _popupRoot.Children.Remove(_promptDrawer);_popupRoot.ColumnDefinitions.Clear();Grid.SetColumn(_rootBorder,0);
            using(Dispatcher.DisableProcessing())
            {
                Width=_primaryWindowWidth;
                if(!double.IsNaN(_primaryWindowLeft))Left=_primaryWindowLeft;
            }
            _rootBorder.IsEnabled=true;
            _promptDrawer=null;_drawerEditor=null;_drawerWarning=null;
            _promptEditorOpen=false;_draftDirty=false;
            if(_deferredTheme.HasValue)
            {
                bool light=_deferredTheme.Value;_deferredTheme=null;_deferredLanguage=false;SetTheme(light);
            }
            else if(_deferredLanguage){_deferredLanguage=false;RebuildForLanguage();}
            else RefreshMessagePreview();
            if(IsVisible&&_editPrompt!=null)_editPrompt.Focus();
        }

        internal static bool ApplyPromptEdit(AppConfig cfg,string target,string original,string edited,bool saved)
        {
            if(cfg==null || !saved || string.Equals(edited,original,StringComparison.Ordinal))return false;
            if(target==null)cfg.SetCommonMessage(edited);
            else cfg.SetThreadMessage(target,edited);
            return true;
        }

        private void ApplyCreditSwitchStyle(CheckBox box)
        {
            const string xaml = @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='CheckBox'>
<Grid Background='Transparent'>
<Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
<ContentPresenter VerticalAlignment='Center'/>
<Border x:Name='track' Grid.Column='1' Width='32' Height='18' CornerRadius='9' Background='#526070' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='8,0,0,0'>
<Ellipse x:Name='knob' Width='12' Height='12' Fill='White' HorizontalAlignment='Left' Margin='3,0'/>
</Border></Grid>
<ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'>
<Setter TargetName='track' Property='Background' Value='#168660'/><Setter TargetName='knob' Property='HorizontalAlignment' Value='Right'/>
</Trigger></ControlTemplate.Triggers></ControlTemplate>";
            box.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
            box.Cursor=Cursors.Hand;
        }

        private void ApplyScopeStyle(ComboBox combo)
        {
            combo.Background=Theme.FreezeBrush(_palette.InputBg);
            combo.Foreground=Theme.FreezeBrush(_palette.ValueText);
            combo.BorderBrush=Theme.FreezeBrush(_palette.CardBorder);
            combo.BorderThickness=new Thickness(1);
            const string xaml=@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ComboBox'>
<Grid><ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'>
<ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border Background='{Binding Background, RelativeSource={RelativeSource AncestorType=ComboBox}}' BorderBrush='{Binding BorderBrush, RelativeSource={RelativeSource AncestorType=ComboBox}}' BorderThickness='1' CornerRadius='7'><Path Data='M 0 0 L 4.5 4.5 L 9 0' Width='9' Height='5' Stroke='{Binding Foreground, RelativeSource={RelativeSource AncestorType=ComboBox}}' StrokeThickness='1.2' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Opacity='0.8' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,12,0'/></Border></ControlTemplate></ToggleButton.Template>
</ToggleButton><ContentPresenter Content='{TemplateBinding SelectionBoxItem}' Margin='10,0,28,0' VerticalAlignment='Center' IsHitTestVisible='False' />
<Popup x:Name='PART_Popup' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'>
<Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='7' MinWidth='{TemplateBinding ActualWidth}' MaxHeight='{TemplateBinding MaxDropDownHeight}' Padding='4'>
<ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled' CanContentScroll='True'><ItemsPresenter/></ScrollViewer></Border></Popup></Grid></ControlTemplate>";
            combo.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
            Style items=new Style(typeof(ComboBoxItem));
            items.Setters.Add(new Setter(Control.ForegroundProperty,Theme.FreezeBrush(_palette.ValueText)));
            items.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8,5,8,5)));
            items.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent));
            const string itemXaml=@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ComboBoxItem'>
<Border Background='{TemplateBinding Background}' CornerRadius='5' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border></ControlTemplate>";
            items.Setters.Add(new Setter(Control.TemplateProperty,(ControlTemplate)System.Windows.Markup.XamlReader.Parse(itemXaml)));
            Trigger hi=new Trigger {Property=ComboBoxItem.IsHighlightedProperty,Value=true}; hi.Setters.Add(new Setter(Control.BackgroundProperty,Theme.FreezeBrush(_palette.ButtonHoverBg))); items.Triggers.Add(hi);
            Trigger sel=new Trigger {Property=ComboBoxItem.IsSelectedProperty,Value=true}; sel.Setters.Add(new Setter(Control.BackgroundProperty,Theme.FreezeBrush(_palette.CardSelectedBg))); items.Triggers.Add(sel);
            combo.ItemContainerStyle=items;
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

        private void SaveMessageDraft()
        {
            if (!_draftDirty || _msgBox == null) return;
            _draftDirty = false;
            string text = _msgBox.Text.Trim();
            if (_editingThreadId == null) _config.SetCommonMessage(text);
            else _config.SetThreadMessage(_editingThreadId, text);
            _config.Save();
        }

        // Describe each selected target, not merely the aggregate count. Billing and
        // due time are rechecked at dispatch, since a future reset cannot be guaranteed.
        private bool CreditsPauseKnown(long now)
        {
            return !_config.AllowCredits&&CodexMonitor.IsOrdinaryUsageBlocked(_snapshot,now);
        }

        internal string GetResetPreviewStatus(ThreadInfo ti)
        {
            if (ti == null) return Loc.T("не найден в списке", "not in the current list", "немає в поточному списку");
            long now=CodexMonitor.NowEpoch();
            bool creditPause=CreditsPauseKnown(now);
            bool running=ti.InProgress||ti.State==ThreadStateKind.Working;
            if(creditPause&&running&&_config.AutoEnabled)
                return Loc.T("кредиты выкл. · остановка не подтверждена", "credits off · stop unconfirmed", "кредити вимкнено · зупинку не підтверджено");
            if (!_config.AutoEnabled) return Loc.T("авто выключено", "auto off", "авто вимкнено");
            SentRecord record = null;
            if (_config.SentHistory != null) _config.SentHistory.TryGetValue(ti.Id, out record);
            if (record != null && record.HasPending)
                return Loc.T("ожидает подтверждения отправки", "awaiting delivery confirmation", "очікує підтвердження надсилання");
            if (running) return Loc.T("пропуск: уже работает", "skipped: already working", "пропуск: уже працює");
            if (ti.State == ThreadStateKind.OldLimit)
                return Loc.T("пропуск: старый лимит", "skipped: old limit", "пропуск: застарілий ліміт");
            if(creditPause&&(ti.HitLimit||ti.State==ThreadStateKind.Limit5h||ti.State==ThreadStateKind.LongLimit||CodexTrayApp.IsAutoRecipient(_config,ti,_snapshot)))
                return Loc.T("пауза · кредиты выкл., ждёт сброса", "paused · credits off, waiting for reset", "пауза · кредити вимкнено, очікує скидання");
            if (!CodexTrayApp.IsAutoRecipient(_config, ti, _snapshot))
                return (ti.State == ThreadStateKind.LongLimit || _snapshot.WeeklyBlocked)
                    ? Loc.T("пауза: недельный лимит", "paused: weekly limit", "пауза: тижневий ліміт")
                    : Loc.T("пропуск: не остановлен лимитом", "skipped: not stopped by a limit", "пропуск: не зупинено лімітом");
            long? reset = CodexMonitor.ComputeEffectiveReset(ti, _snapshot);
            bool paid = _config.AllowCredits && ti.HitLimit && CodexMonitor.CanUseCreditsNow(_snapshot, now);
            long? due = CodexTrayApp.DueWindow(_config,ti,_snapshot,now,_snapshot.ObservedResetWindowEpoch,_snapshot.ObservedResetAtEpoch);
            bool recovered = CodexMonitor.HasRecoveredLimit(ti,_snapshot,now);
            long? identity = due ?? (recovered && _snapshot.ObservedResetWindowEpoch.HasValue ? _snapshot.ObservedResetWindowEpoch : reset);
            if (identity.HasValue && record != null && CodexTrayApp.AlreadyAttempted(record,identity.Value,ti,CodexTrayApp.IsContinuousRecipient(_config,ti)))
                return CodexTrayApp.IsContinuousRecipient(_config,ti)
                    ? Loc.T("этот ход уже продолжен", "already continued this turn", "цей хід уже продовжено")
                    : Loc.T("уже отправлено в этом окне", "already sent for this window", "уже надіслано в цьому вікні");
            if (due.HasValue)
                return Loc.T("в очереди на проверку", "queued for eligibility check", "у черзі на перевірку");
            if (!paid && ((ti.State == ThreadStateKind.LongLimit && !recovered) || _snapshot.WeeklyBlocked))
                return Loc.T("пауза: недельный лимит", "paused: weekly limit", "пауза: тижневий ліміт");
            if (!CodexMonitor.CanDispatch(_snapshot, _config.AllowCredits, now))
                return Loc.T("пауза: проверка квоты и кредитов", "paused: quota and credit check", "пауза: перевірка квоти й кредитів");
            if (!paid && !reset.HasValue && !_snapshot.ObservedResetWindowEpoch.HasValue)
                return Loc.T("ожидает данных о сбросе", "waiting for reset data", "очікує даних про скидання");
            if (recovered && ti.RetryEpoch.HasValue && now - ti.RetryEpoch.Value > 6 * 3600 && !_snapshot.ObservedResetWindowEpoch.HasValue)
                return Loc.T("пропуск: старый лимит", "skipped: old limit", "пропуск: застарілий ліміт");
            return Loc.T("после сброса и проверки квоты", "after reset and quota check", "після скидання й перевірки квоти");
        }

        internal static DoubleAnimation MakeRecipientHeightAnimation(double from,double to)
        {
            return new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(230))
            {
                EasingFunction=new CubicEase { EasingMode=EasingMode.EaseOut },FillBehavior=FillBehavior.HoldEnd
            };
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PopupWindowPos
        {
            public IntPtr Hwnd,InsertAfter;
            public int X,Y,Width,Height;
            public uint Flags;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);

        public void SetPopupAnchor(bool taskbarAtTop,int workTop,int workBottom)
        {
            _popupAnchorAtTop=taskbarAtTop;_popupWorkTop=workTop;_popupWorkBottom=workBottom;
        }

        private bool StartNativeRecipientAnchor()
        {
            if(_recipientNativeAnchorActive)return true;
            if(_popupNativeSource==null||!IsVisible||IsPromptEditorOpen)return false;
            Interop.RECT rect;
            if(!Interop.GetWindowRect(_popupNativeSource.Handle,out rect)||rect.Bottom<=rect.Top)return false;
            _recipientAnchorX=rect.Left;_recipientAnchorY=_popupAnchorAtTop?rect.Top:rect.Bottom;
            _recipientNativeAnchorActive=true;return true;
        }

        private IntPtr AnchorNativeRecipientResize(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled)
        {
            const int WM_WINDOWPOSCHANGING=0x0046;
            if(message!=WM_WINDOWPOSCHANGING||!_recipientNativeAnchorActive||lParam==IntPtr.Zero||IsPromptEditorOpen)return IntPtr.Zero;
            PopupWindowPos pos=(PopupWindowPos)Marshal.PtrToStructure(lParam,typeof(PopupWindowPos));
            if((pos.Flags&Interop.SWP_NOSIZE)!=0)return IntPtr.Zero;
            if(pos.Height<=0)return IntPtr.Zero;
            pos.X=_recipientAnchorX;
            pos.Y=_popupAnchorAtTop?_recipientAnchorY:Math.Max(_popupWorkTop,_recipientAnchorY-pos.Height);
            if(_popupAnchorAtTop&&_popupWorkBottom!=int.MaxValue&&pos.Y+pos.Height>_popupWorkBottom)
                pos.Y=Math.Max(_popupWorkTop,_popupWorkBottom-pos.Height);
            // WPF normally resizes with SWP_NOMOVE. Move and resize this HWND in the
            // very same native transaction; no intermediate unanchored frame.
            pos.Flags&=~Interop.SWP_NOMOVE;
            Marshal.StructureToPtr(pos,lParam,false);
            return IntPtr.Zero;
        }

        private void ResetRecipientAnimation()
        {
            _recipientResizeGeneration++;
            if(_recipientScroll==null)return;
            _recipientScroll.Height=double.NaN;
            _recipientScroll.BeginAnimation(HeightProperty,null);
        }

        private void ResetTabAnimation()
        {
            _tabResizeGeneration++;
            _tabHeightTransitionActive=false;
            if(_tabScroll==null)return;
            _tabScroll.Height=double.NaN;
            _tabScroll.BeginAnimation(HeightProperty,null);
            _tabScroll.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        }

        private void FinishRecipientResize(bool immediately=false)
        {
            ResetRecipientAnimation();
            ResetTabAnimation();
            if(!_recipientNativeAnchorActive)return;
            int version=_recipientResizeGeneration;
            int tabVersion=_tabResizeGeneration;
            Action release=delegate
            {
                if(version!=_recipientResizeGeneration||tabVersion!=_tabResizeGeneration||!_recipientNativeAnchorActive)return;
                // Process the last automatic measure while the native anchor is still set.
                if(IsVisible)UpdateLayout();
                _recipientNativeAnchorActive=false;
                if(IsVisible&&RecipientHeightTransitionCompleted!=null)RecipientHeightTransitionCompleted();
            };
            if(immediately)release();
            else Dispatcher.BeginInvoke(DispatcherPriority.Loaded,release);
        }

        private void ReflowTabHeight(double previousHeight)
        {
            ScrollViewer scroll=_tabScroll;
            if(scroll==null)return;
            double width=scroll.ActualWidth;
            bool animate=IsVisible&&!IsPromptEditorOpen&&width>=20&&previousHeight>=1&&StartNativeRecipientAnchor();
            ResetTabAnimation();
            if(!animate){FinishRecipientResize(true);return;}

            // Measure the actual destination page (the ScrollViewer itself can still
            // report the outgoing page's cached desired height until the next arrange).
            // The viewport can use its full width when the page fits, otherwise it
            // will be capped and its automatic scrollbar restored after the animation.
            Border page=_automationTab?_automationPage:_limitsPage;
            page.InvalidateMeasure();
            page.Measure(new Size(width,double.PositiveInfinity));
            double desired=Math.Max(0,Math.Min(scroll.MaxHeight,page.DesiredSize.Height));
            double from=Math.Min(scroll.MaxHeight,previousHeight);
            if(Math.Abs(desired-from)<1){FinishRecipientResize();return;}
            _tabHeightTransitionActive=true;
            int version=_tabResizeGeneration;
            // Prevent the transient overflow of the taller panel from flashing a
            // scrollbar while the viewport is still opening. Auto is restored after
            // the final measure; genuinely overflowing content remains scrollable.
            scroll.VerticalScrollBarVisibility=ScrollBarVisibility.Hidden;
            scroll.Height=from;
            DoubleAnimation animation=MakeRecipientHeightAnimation(from,desired);
            animation.Completed+=delegate
            {
                if(_tabResizeGeneration==version&&ReferenceEquals(_tabScroll,scroll))FinishRecipientResize();
            };
            scroll.BeginAnimation(HeightProperty,animation,HandoffBehavior.SnapshotAndReplace);
        }

        // The size-to-content animation remains local to the recipient list. The
        // HWND hook anchors each real resize atomically; the app's usual positioning
        // is suspended until the final frame, rather than issuing a second move.
        private void ReflowRecipientHeight(double previousHeight)
        {
            ScrollViewer scroll=_recipientScroll;
            if(scroll==null)return;
            // A polling update can change recipient rows while a tab is growing.
            // Do not start a second clock or release the shared native anchor.
            if(_tabHeightTransitionActive)
            {
                ResetRecipientAnimation();
                if(_automationTab&&_tabScroll!=null)ReflowTabHeight(_tabScroll.ActualHeight);
                return;
            }
            if(!_automationTab)
            {
                // Preserve/release an anchor if a polling refresh arrives exactly
                // between the final tab frame and its queued Loaded-priority cleanup.
                if(_recipientNativeAnchorActive)FinishRecipientResize();
                else ResetRecipientAnimation();
                return;
            }
            double width=scroll.ActualWidth;
            bool animate=IsVisible&&!IsPromptEditorOpen&&width>=20&&previousHeight>=1&&StartNativeRecipientAnchor();
            ResetRecipientAnimation();
            if(!animate){FinishRecipientResize(true);return;}
            // The ScrollViewer can return its old cached desired height until the
            // next arrange. Measure the newly replaced StackPanel rows themselves.
            double contentWidth=scroll.ViewportWidth>20?scroll.ViewportWidth:width;
            _recipientList.InvalidateMeasure();
            _recipientList.Measure(new Size(contentWidth,double.PositiveInfinity));
            double desired=Math.Max(0,Math.Min(scroll.MaxHeight,_recipientList.DesiredSize.Height));
            double from=Math.Min(scroll.MaxHeight,previousHeight);
            if(Math.Abs(desired-from)<1){FinishRecipientResize();return;}
            int version=_recipientResizeGeneration;
            scroll.Height=from;
            DoubleAnimation animation=MakeRecipientHeightAnimation(from,desired);
            animation.Completed+=delegate
            {
                if(_recipientResizeGeneration==version&&ReferenceEquals(_recipientScroll,scroll))FinishRecipientResize();
            };
            scroll.BeginAnimation(HeightProperty,animation,HandoffBehavior.SnapshotAndReplace);
        }

        public void RefreshMessagePreview()
        {
            if (_messageScope == null || _recipientList == null || _syncingEditor) return;
            if (_creditState != null)
            {
                long now = CodexMonitor.NowEpoch();
                bool fresh = _snapshot.QuotaObservedEpoch.HasValue && _snapshot.QuotaObservedEpoch.Value <= now &&
                    now - _snapshot.QuotaObservedEpoch.Value <= 90;
                string balance = !fresh ? null : _snapshot.UnlimitedCredits == true ? "∞" :
                    _snapshot.CreditBalance.HasValue ? _snapshot.CreditBalance.Value.ToString("G29") :
                    _snapshot.HasCredits == false ? "0" : null;
                _creditState.Text = balance == null
                    ? Loc.T("Баланс кредитов не подтверждён", "Credit balance unverified", "Баланс кредитів не підтверджено")
                    : Loc.T("Баланс кредитов: ", "Credit balance: ", "Баланс кредитів: ") + balance;
                if (_config.AllowCredits && CodexMonitor.CanUseCreditsNow(_snapshot, now))
                    _creditState.Text += Loc.T(" · продолжение за кредиты", " · continuations use credits", " · продовження за кредити");
                else if(CreditsPauseKnown(now))
                    _creditState.Text += Loc.T(" · ждёт сброса", " · waiting for reset", " · очікує скидання");
                else if(!fresh||!_snapshot.OrdinaryUsageAllowed.HasValue)
                    _creditState.Text = balance==null?Loc.T("Баланс и квота не подтверждены","Balance and quota unverified","Баланс і квоту не підтверджено"):
                        _creditState.Text+Loc.T(" · квота не подтверждена", " · quota unverified", " · квоту не підтверджено");
            }
            var choices = new List<ScopeChoice>();
            if (!_individualView) choices.Add(new ScopeChoice { Title = Loc.T("Общий текст", "Shared message", "Спільний текст") });
            var byId = new Dictionary<string, ThreadInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (ThreadInfo ti in _snapshot.Threads)
                if (ti != null && !string.IsNullOrEmpty(ti.Id)) byId[ti.Id] = ti;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var choiceKey = new System.Text.StringBuilder(_individualView ? "P" : "S");
            var previewKey = new System.Text.StringBuilder();
            var previewLines = new List<string>();
            var previewTips = new List<string>();
            foreach (string id in _config.SelectedThreadIds ?? new List<string>())
            {
                if (string.IsNullOrWhiteSpace(id) || !seen.Add(id)) continue;
                ThreadInfo ti; byId.TryGetValue(id, out ti);
                string title = ti != null && !string.IsNullOrWhiteSpace(ti.Title) ? ti.Title : id;
                if (_individualView) choices.Add(new ScopeChoice { Id = id, Title = title });
                // Length prefixes avoid collisions for human-written chat titles.
                choiceKey.Append(id.Length).Append(':').Append(id).Append(title.Length).Append(':').Append(title);
                string line = title + " · " + GetResetPreviewStatus(ti);
                string tip = Loc.T("Следующий текст: ", "Next message: ", "Наступний текст: ") + _config.GetMessageForThread(id);
                previewLines.Add(line); previewTips.Add(tip);
                previewKey.Append(line.Length).Append(':').Append(line).Append(tip.Length).Append(':').Append(tip);
            }
            if (_individualView && choices.Count==0)
                choices.Add(new ScopeChoice { Title=Loc.T("Выберите чат","Choose a chat","Виберіть чат") });
            if (_scopeChoicesKey != choiceKey.ToString())
            {
                _scopeChoicesKey = choiceKey.ToString();
                if (_editingThreadId != null && !seen.Contains(_editingThreadId))
                {
                    SaveMessageDraft();
                    _editingThreadId = null;
                }
                if (_individualView && _editingThreadId==null && choices.Count>0) _editingThreadId=choices[0].Id;
                _syncingEditor = true;
                try
                {
                    _messageScope.ItemsSource = choices;
                    _messageScope.SelectedIndex = Math.Max(0, choices.FindIndex(delegate(ScopeChoice c)
                        { return string.Equals(c.Id, _editingThreadId, StringComparison.OrdinalIgnoreCase); }));
                }
                finally { _syncingEditor = false; }
            }
            if (_recipientsKey != previewKey.ToString())
            {
                _recipientsKey = previewKey.ToString();
                double previousHeight=_recipientScroll==null?0:_recipientScroll.ActualHeight;
                _recipientList.Children.Clear();
                if (previewLines.Count == 0)
                    _recipientList.Children.Add(MakeMetricText(Loc.T("Никому: выбери хотя бы один чат.", "No recipients: select at least one chat.", "Нікому: вибери хоча б один чат.")));
                for (int i = 0; i < previewLines.Count; i++)
                {
                    TextBlock line = MakeMetricText("• " + previewLines[i]);
                    line.TextWrapping = TextWrapping.Wrap;
                    line.Margin = new Thickness(0, 0, 0, 2);
                    SetTip(line, previewTips[i]);
                    _recipientList.Children.Add(line);
                }
                ReflowRecipientHeight(previousHeight);
            }
            if (_inheritBtn != null)
            {
                _inheritBtn.Visibility = _editingThreadId == null ? Visibility.Collapsed : Visibility.Visible;
                bool hasOverride=_editingThreadId!=null&&_config.GetThreadMessageOverride(_editingThreadId)!=null;
                _inheritBtn.IsEnabled=hasOverride;
                _inheritBtn.Opacity=hasOverride?1.0:0.48;
                if(!Equals(_inheritBtn.Tag,hasOverride))
                {
                    _inheritBtn.Tag=hasOverride;
                    SetTip(_inheritBtn,hasOverride?Loc.T("Убрать отдельный текст: при следующей отправке будет «продолжи»", "Remove this prompt: the next message will be “continue”", "Прибрати окремий текст: наступним повідомленням буде «продовжуй»"):
                        Loc.T("Уже используется стандартный текст «продолжи»", "Already using the default “continue” prompt", "Уже використовується стандартний текст «продовжуй»"));
                }
            }
            if (_msgBox != null && !_draftDirty)
            {
                bool noChat=_individualView && _editingThreadId==null;
                _msgBox.IsReadOnly=noChat;
                string next = noChat ? "" : _editingThreadId == null ? _config.GetCommonMessage() : _config.GetMessageForThread(_editingThreadId);
                if (_msgBox.Text != next)
                {
                    _syncingEditor = true;
                    try { _msgBox.Text = next ?? ""; }
                    finally { _syncingEditor = false; }
                }
            }
            UpdateEditorCount();
        }

        private void SaveInputs()
        {
            SaveMessageDraft();
            if (_bufBox != null)
            {
                int b;
                if (int.TryParse(_bufBox.Text.Trim(), out b))
                    _config.BufferSec = Math.Max(5, Math.Min(600, b));
                _bufBox.Text = _config.BufferSec.ToString();
            }
            _config.Save();
            RefreshMessagePreview();
            UpdateEditorCount();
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

            UpdateChipVisual(_pillAutoAfterReset, _config.AutoEnabled);
            UpdateChipVisual(_pillOnlyLimit, _config.OnlyOnLimit);
            UpdateMasterSwitchVisual();

            if (_logLine != null && string.IsNullOrEmpty(_statusLogText))
            {
                _logLine.Text = _config.AutoEnabled
                    ? Loc.T("Готов к отправке", "Ready to send", "Готовий до надсилання")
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
            RefreshPetOnPoll();
            long now = CodexMonitor.NowEpoch();

            // Status pill
            bool creditPause=CreditsPauseKnown(now);
            bool hasSelected=_config.SelectedThreadIds!=null&&_config.SelectedThreadIds.Count>0;
            if(creditPause&&hasSelected&&_config.AutoEnabled)
            {
                _statusDot.Fill=Theme.FreezeBrush(Color.FromRgb(0xFB,0xBF,0x24));
                _statusBadgeText.Text=Loc.T("Пауза · кредиты выкл.","Paused · credits off","Пауза · кредити вимк.");
            }
            else if (!_snapshot.HasRateLimits && _snapshot.Threads.Count == 0)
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
                _statusBadgeText.Text = Loc.T("Codex • онлайн", "Codex • Live", "Codex • онлайн");
            }

            if (string.IsNullOrWhiteSpace(_snapshot.PlanType))
            {
                _planText.Text = Loc.T("Нет данных", "No data");
            }
            else
            {
                string plan = char.ToUpper(_snapshot.PlanType[0]) + _snapshot.PlanType.Substring(1);
                _planText.Text = string.Format(Loc.T("План {0}", "{0} plan", "План {0}"), plan);
            }

            // A rate-limit event may contain just one window; a missing window is not 0% used.
            bool has5 = _snapshot.HasRateLimits && _snapshot.HasPrimaryQuota;
            bool has7 = _snapshot.HasRateLimits && _snapshot.HasSecondaryQuota;
            double rem5 = _snapshot.Remaining5hPct;
            double used5 = Math.Max(0, 100.0 - rem5);
            Color qCol = has5 ? Theme.GetQuotaColor(rem5, _isLight) : _palette.MutedText;
            _pct5Big.Text = has5 ? (Math.Round(rem5).ToString("0") + "%") : "—%";
            _pct5Big.Foreground = Theme.FreezeBrush(qCol);

            if (has5 && _snapshot.EffectiveResetEpoch.HasValue)
            {
                long ep = _snapshot.EffectiveResetEpoch.Value;
                DateTime dt = CodexMonitor.EpochToLocal(ep);
                long sendAt = ep + _config.BufferSec;
                if (now < ep)
                    _resetSubText.Text = Loc.T("↻ " + dt.ToString("HH:mm") + " · " + Theme.FormatCompactCountdown(ep - now),
                                               "↻ " + dt.ToString("HH:mm") + " · " + Theme.FormatCompactCountdown(ep - now));
                else if (now < sendAt)
                    _resetSubText.Text = string.Format(Loc.T("пауза {0}с", "buffer {0}s", "пауза {0} с"), sendAt - now);
                else
                    _resetSubText.Text = Loc.T("сбросилось ", "reset ", "скинуто о ") + dt.ToString("HH:mm");
            }
            else
            {
                _resetSubText.Text = "—";
            }

            double trackW5 = _bar5Track.ActualWidth > 10 ? _bar5Track.ActualWidth : 294;
            _bar5Fill.Width = has5 ? Math.Max(0, trackW5 * (rem5 / 100.0)) : 0;
            _bar5Fill.Background = Theme.FreezeBrush(qCol);

            double used7 = Math.Min(100.0, Math.Max(0.0, _snapshot.UsedWeeklyPct));
            _mUsedText.Text = has5
                ? string.Format(Loc.T("Расход {0:0}%", "Used {0:0}%", "Використано {0:0}%"), used5)
                : Loc.T("Расход —%", "Used —%");
            _mWeekText.Text = has7
                ? string.Format(Loc.T("Нед. расход {0:0}%", "Week used {0:0}%", "Тижд. витрати {0:0}%"), used7)
                : Loc.T("Нед. расход —%", "Week used —%", "Тижд. витрати —%");
            _mWeekDateText.Text = has7 && _snapshot.ResetWeeklyEpoch.HasValue
                ? Loc.T("до ", "", "до ") + CodexMonitor.EpochToLocal(_snapshot.ResetWeeklyEpoch.Value).ToString(Loc.LanguageCode == "en" ? "MM/dd" : "dd.MM")
                : "—";

            UpdateChatUsage();

            double trackW7 = _bar7Track.ActualWidth > 10 ? _bar7Track.ActualWidth : 150;
            _bar7Fill.Width = has7 ? Math.Max(0, trackW7 * (used7 / 100.0)) : 0;
            _bar7Fill.Background = Theme.FreezeBrush(has7 ? Theme.GetWeeklyColor(100.0 - used7, _isLight) : _palette.MutedText);
            _weekBarLeft.Text = has7
                ? string.Format(Loc.T("Нед. расход {0:0}%", "Week used {0:0}%", "Тижд. витрати {0:0}%"), used7)
                : Loc.T("Нед. расход —", "Week used —", "Тижд. витрати —");
            _weekBarRight.Text = has7 && _snapshot.ResetWeeklyEpoch.HasValue
                ? CodexMonitor.EpochToLocal(_snapshot.ResetWeeklyEpoch.Value).ToString(Loc.LanguageCode != "en" ? "dd.MM HH:mm" : "MM/dd HH:mm")
                : "";

            // Multi-chat list
            System.Text.StringBuilder keySb = new System.Text.StringBuilder();
            keySb.Append(Loc.LanguageCode + "|").Append(_snapshot.EmptyReason ?? "").Append('|').Append(_snapshot.ActiveCodexHome ?? "").Append('|');
            keySb.Append(creditPause&&_config.AutoEnabled?'P':'N').Append('|');
            HashSet<string> sel = new HashSet<string>(_config.SelectedThreadIds ?? new List<string>());
            for (int i = 0; i < _snapshot.Threads.Count; i++)
            {
                ThreadInfo ti = _snapshot.Threads[i];
                keySb.Append(ti.Id).Append(':').Append((int)ti.State).Append(':').Append(ti.InProgress?'W':'I').Append(':').Append(sel.Contains(ti.Id) ? '1' : '0').Append('|');
            }
            string listKey = keySb.ToString();
            if (listKey != _lastChatListKey)
            {
                _lastChatListKey = listKey;
                RebuildChatList(_snapshot.Threads, sel, now);
            }
            _selCountSub.Text = Loc.T("Выбрано чатов: ", "Selected: ", "Вибрано чатів: ") + sel.Count;
            RefreshMessagePreview();
            if (_overviewStatus != null)
            {
                _overviewStatus.Text = Loc.T("Выбрано: ","Selected: ","Вибрано: ") + sel.Count +
                    (_config.AutoEnabled ? Loc.T(" · Авто включено"," · Auto on"," · Авто увімкнено") : Loc.T(" · Авто выключено"," · Auto off"," · Авто вимкнено")) +
                    (_config.AllowCredits ? Loc.T("\nКредиты разрешены","\nCredits allowed","\nКредити дозволено") : Loc.T("\nКредиты выключены","\nCredits off","\nКредити вимкнено"));
                if(creditPause&&hasSelected)_overviewStatus.Text+=Loc.T(" · ждём сброса"," · waiting for reset"," · очікуємо скидання");
            }
            UpdateToggleHighlights();
        }

        private void RebuildChatList(List<ThreadInfo> threads, HashSet<string> sel, long now)
        {
            double previousOffset=_chatScroll==null?0:_chatScroll.VerticalOffset;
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
                if(isSel&&_config.AutoEnabled&&CreditsPauseKnown(now)&&(ti.InProgress||ti.State==ThreadStateKind.Working))
                { dotCol=Color.FromRgb(0xFB,0xBF,0x24); subCol=dotCol; stText=Loc.T("остановка не подтверждена","stop unconfirmed","зупинку не підтверджено"); }
                else if (ti.State == ThreadStateKind.Working)
                { dotCol = Color.FromRgb(0x38, 0xBD, 0xF8); subCol = dotCol; stText = Loc.T("работает", "working"); }
                else if (ti.State == ThreadStateKind.OldLimit)
                { dotCol = _palette.MutedText; subCol = _palette.MutedText; stText = Loc.T("старый лимит", "old limit"); }
                else if (CodexMonitor.HasRecoveredLimit(ti,_snapshot,now))
                {
                    long? due = CodexTrayApp.DueWindow(_config,ti,_snapshot,now,_snapshot.ObservedResetWindowEpoch,_snapshot.ObservedResetAtEpoch);
                    SentRecord prior;
                    if (due.HasValue && _config.SentHistory != null && _config.SentHistory.TryGetValue(tid,out prior) && CodexTrayApp.AlreadyAttempted(prior,due.Value,ti))
                    { dotCol = _palette.MutedText; subCol = dotCol; stText = Loc.T("уже отправлено в этом окне", "already sent for this window", "уже надіслано в цьому вікні"); }
                    else
                    { dotCol = Color.FromRgb(0x34,0xD3,0x99); subCol = dotCol; stText = Loc.T("готов к отправке", "Ready to send", "готовий до надсилання"); }
                }
                else if (ti.State == ThreadStateKind.ReadyAfterLimit)
                { dotCol = Color.FromRgb(0xFB,0xBF,0x24); subCol = dotCol; stText = Loc.T("пауза: проверка квоты и кредитов", "paused: quota and credit check", "пауза: перевірка квоти й кредитів"); }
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
                    List<string> selectedIds = new List<string>(_config.SelectedThreadIds ?? new List<string>());
                    if (selectedIds.Contains(tid)) selectedIds.Remove(tid);
                    else selectedIds.Add(tid);
                    _config.SelectedThreadIds = selectedIds;
                    _config.Save();
                    _lastChatListKey = null;
                    UpdateSnapshot(_snapshot);
                };
                _chatListPanel.Children.Add(row);
            }
            if(_chatScroll!=null&&previousOffset>0)_chatScroll.ScrollToVerticalOffset(previousOffset);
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
