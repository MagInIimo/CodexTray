using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
namespace CodexTray {
class NativeReview {
 static T Field<T>(PopupWindow p,string n){return (T)typeof(PopupWindow).GetField(n,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(p);}
 static void Pump(int ms){var frame=new DispatcherFrame();var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};timer.Tick+=delegate{timer.Stop();frame.Continue=false;};timer.Start();Dispatcher.PushFrame(frame);}
 static void Check(bool ok,string s){if(!ok)throw new Exception(s);Console.WriteLine("PASS "+s);}
 static void Run(bool anchorTop) {
  Loc.SetLanguage("en");
  var cfg=new AppConfig{MemoryOnly=true};cfg.AutoEnabled=true;
  var snap=new CodexSnapshot();
  for(int i=1;i<=5;i++)snap.Threads.Add(new ThreadInfo{Id="fixture-"+i,Title="Selected fixture "+i,State=ThreadStateKind.Completed});
  cfg.SelectedThreadIds=new List<string>{"fixture-1"};
  var popup=new PopupWindow(cfg,false){ShowActivated=false,Topmost=false,Opacity=0,Left=-4000,Top=-3000,IsHitTestVisible=false};
  typeof(PopupWindow).GetField("_petReadPending",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(popup,true);
  popup.SelectAutomationTab(true);Field<ScrollViewer>(popup,"_tabScroll").MaxHeight=2000;
  popup.UpdateSnapshot(snap);popup.SetPopupAnchor(anchorTop,int.MinValue,int.MaxValue);
  popup.Show();popup.UpdateLayout();Pump(100);
  var scroll=Field<ScrollViewer>(popup,"_recipientScroll");IntPtr hwnd=new WindowInteropHelper(popup).Handle;Interop.RECT baseline;
  Interop.GetWindowRect(hwnd,out baseline);
  Console.WriteLine("BASE "+(anchorTop?"TOP":"BOTTOM")+" x="+baseline.Left+" y="+baseline.Top+" h="+(baseline.Bottom-baseline.Top)+" b="+baseline.Bottom+" sv="+scroll.ActualHeight);
  var sw=Stopwatch.StartNew();var samples=new List<Interop.RECT>();
  HwndSource source=HwndSource.FromHwnd(hwnd);
  HwndSourceHook observer=delegate(IntPtr n,int msg,IntPtr wp,IntPtr lp,ref bool handled) {
   if(msg==0x0047){Interop.RECT rr; if(Interop.GetWindowRect(hwnd,out rr)){samples.Add(rr);Console.WriteLine(sw.ElapsedMilliseconds+"ms x="+rr.Left+" y="+rr.Top+" h="+(rr.Bottom-rr.Top)+" b="+rr.Bottom+" sv="+scroll.Height+" active="+popup.IsRecipientHeightTransitionActive);}}return IntPtr.Zero;};
  source.AddHook(observer);
  var polling=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(15)};
  polling.Tick+=delegate{Interop.RECT rr;if(Interop.GetWindowRect(hwnd,out rr))samples.Add(rr);};polling.Start();
  cfg.SelectedThreadIds=new List<string>{"fixture-1","fixture-2","fixture-3"};popup.UpdateSnapshot(snap);
  Console.WriteLine("AFTER CHANGE sv.Height="+scroll.Height+" desiredRows="+Field<StackPanel>(popup,"_recipientList").DesiredSize.Height+" native active="+popup.IsRecipientHeightTransitionActive);
  Pump(330);polling.Stop();
  Interop.RECT final;Interop.GetWindowRect(hwnd,out final);
  Check(final.Bottom-final.Top>baseline.Bottom-baseline.Top,"native popup actually grows");
  int edge=anchorTop?baseline.Top:baseline.Bottom;int maxError=0,maxX=0;var heights=new HashSet<int>();
  foreach(Interop.RECT rr in samples){maxError=Math.Max(maxError,Math.Abs((anchorTop?rr.Top:rr.Bottom)-edge));maxX=Math.Max(maxX,Math.Abs(rr.Left-baseline.Left));heights.Add(rr.Bottom-rr.Top);}
  Console.WriteLine("distinct heights="+heights.Count+" max edge error="+maxError+" max x error="+maxX);
  Check(heights.Count>=3&&maxError<=1&&maxX<=1,"native frames keep anchored edge and horizontal position");
    baseline=final;samples.Clear();sw.Restart();polling.Start();
  cfg.SelectedThreadIds=new List<string>{"fixture-1"};popup.UpdateSnapshot(snap);Pump(42);
  cfg.SelectedThreadIds=new List<string>{"fixture-1","fixture-2"};popup.UpdateSnapshot(snap);Pump(35);
  cfg.SelectedThreadIds=new List<string>{"fixture-1"};popup.UpdateSnapshot(snap);Pump(330);polling.Stop();
  Interop.GetWindowRect(hwnd,out final);
  edge=anchorTop?baseline.Top:baseline.Bottom;maxError=0;maxX=0;heights.Clear();
  foreach(Interop.RECT rr in samples){maxError=Math.Max(maxError,Math.Abs((anchorTop?rr.Top:rr.Bottom)-edge));maxX=Math.Max(maxX,Math.Abs(rr.Left-baseline.Left));heights.Add(rr.Bottom-rr.Top);}
  Console.WriteLine("Rapid reselect distinct heights="+heights.Count+" max edge error="+maxError+" max x error="+maxX+" final height="+(final.Bottom-final.Top)+" WPF top="+popup.Top);
  Check(heights.Count>=3&&maxError<=1&&maxX<=1&&final.Bottom-final.Top<baseline.Bottom-baseline.Top&&!popup.IsRecipientHeightTransitionActive,"rapid reselect/shrink preserves native anchor and clears animation");
  source.RemoveHook(observer);popup.Close();
 }
 static void RunTabs(bool anchorTop) {
  Loc.SetLanguage("en");
  var cfg=new AppConfig{MemoryOnly=true};cfg.AutoEnabled=true;
  var snap=new CodexSnapshot();
  for(int i=1;i<=5;i++)snap.Threads.Add(new ThreadInfo{Id="fixture-tab-"+i,Title="Selected fixture "+i,State=ThreadStateKind.Completed});
  cfg.SelectedThreadIds=new List<string>{"fixture-tab-1","fixture-tab-2"};
  var popup=new PopupWindow(cfg,false){Title="Offline CodexTray tab resize "+Guid.NewGuid().ToString("N"),ShowActivated=false,Topmost=false,Opacity=0,Left=-4000,Top=-3000,IsHitTestVisible=false};
  typeof(PopupWindow).GetField("_petReadPending",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(popup,true);
  var scroll=Field<ScrollViewer>(popup,"_tabScroll");scroll.MaxHeight=1200;
  popup.UpdateSnapshot(snap);popup.SetPopupAnchor(anchorTop,int.MinValue,int.MaxValue);
  popup.Show();popup.UpdateLayout();Pump(100);
  try {
   IntPtr hwnd=new WindowInteropHelper(popup).Handle;Interop.RECT baseline;
   Interop.GetWindowRect(hwnd,out baseline);
   int originalH=baseline.Bottom-baseline.Top,edge=anchorTop?baseline.Top:baseline.Bottom,x=baseline.Left;
   var samples=new List<Interop.RECT>();
   HwndSource source=HwndSource.FromHwnd(hwnd);
   HwndSourceHook observer=delegate(IntPtr n,int msg,IntPtr wp,IntPtr lp,ref bool handled) {
    if(msg==0x0047){Interop.RECT rr;if(Interop.GetWindowRect(hwnd,out rr))samples.Add(rr);}return IntPtr.Zero;};
   source.AddHook(observer);
   var polling=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(15)};
   polling.Tick+=delegate{Interop.RECT rr;if(Interop.GetWindowRect(hwnd,out rr))samples.Add(rr);};
   Action<string> assertFrames=delegate(string label) {
    int maxError=0,maxX=0;var heights=new HashSet<int>();
    foreach(Interop.RECT r in samples){maxError=Math.Max(maxError,Math.Abs((anchorTop?r.Top:r.Bottom)-edge));maxX=Math.Max(maxX,Math.Abs(r.Left-x));heights.Add(r.Bottom-r.Top);}
    Console.WriteLine(label+" ("+(anchorTop?"TOP":"BOTTOM")+") heights="+heights.Count+" edge drift="+maxError+" x drift="+maxX);
    Check(heights.Count>=3&&maxError<=1&&maxX<=1,label+" native animation anchors every intermediate HWND transaction");
   };
   Console.WriteLine("TAB BASE height="+originalH+" scroll="+scroll.ActualHeight+" desired="+scroll.DesiredSize.Height+" width="+scroll.ActualWidth);
   polling.Start();popup.SelectAutomationTab(true);
   Console.WriteLine("TAB START active="+popup.IsRecipientHeightTransitionActive+" tabActive="+Field<bool>(popup,"_tabHeightTransitionActive")+" scroll constraint="+scroll.Height+" desired="+scroll.DesiredSize.Height+" bar="+scroll.VerticalScrollBarVisibility);
   Check(popup.IsRecipientHeightTransitionActive&&scroll.VerticalScrollBarVisibility==ScrollBarVisibility.Hidden,"Tab expansion begins anchored and hides temporary scrollbar");
   // A concurrent recipient-list change must not release the tab anchor or snap the panel.
   Pump(45);cfg.SelectedThreadIds.Add("fixture-tab-3");popup.UpdateSnapshot(snap);
   Pump(380);polling.Stop();
   Interop.RECT final;Interop.GetWindowRect(hwnd,out final);int expandedH=final.Bottom-final.Top;
   Check(expandedH>originalH+20&&!popup.IsRecipientHeightTransitionActive&&scroll.VerticalScrollBarVisibility==ScrollBarVisibility.Auto&&double.IsNaN(scroll.Height),"Overview to automation grows and restores natural auto-scrolling");
   assertFrames("Limits to Auto");
   samples.Clear();polling.Start();popup.SelectAutomationTab(false);
   Check(popup.IsRecipientHeightTransitionActive&&scroll.VerticalScrollBarVisibility==ScrollBarVisibility.Hidden,"Tab collapse begins anchored without flashing scrollbar");
   Pump(360);polling.Stop();Interop.GetWindowRect(hwnd,out final);
   Check(Math.Abs(final.Bottom-final.Top-originalH)<=1&&!popup.IsRecipientHeightTransitionActive&&double.IsNaN(scroll.Height)&&scroll.VerticalScrollBarVisibility==ScrollBarVisibility.Auto,"Automation to overview restores original natural height exactly");
   assertFrames("Auto to Limits");
   samples.Clear();polling.Start();
   popup.SelectAutomationTab(true);Pump(50);popup.SelectAutomationTab(false);Pump(45);popup.SelectAutomationTab(true);Pump(50);popup.SelectAutomationTab(false);
   Pump(360);polling.Stop();Interop.GetWindowRect(hwnd,out final);
   Check(Math.Abs(final.Bottom-final.Top-originalH)<=1&&!popup.IsRecipientHeightTransitionActive&&double.IsNaN(scroll.Height)&&scroll.VerticalScrollBarVisibility==ScrollBarVisibility.Auto,
         "Rapid reversing toggles discard stale clocks and settle at original geometry");
   assertFrames("Rapid reverse");
   source.RemoveHook(observer);
   scroll.MaxHeight=220;popup.UpdateLayout();popup.SelectAutomationTab(true);Pump(360);
   Check(scroll.VerticalScrollBarVisibility==ScrollBarVisibility.Auto&&scroll.ScrollableHeight>0,"Small work-area viewport still supports genuine overflow scrolling");
  } finally { popup.Close(); }
 }
 [STAThread] static void Main(){
  try{Interop.SetProcessDpiAwarenessContext(Interop.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);}catch{}
  const string windows = @"C:\Windows", textInputHost = @"C:\Windows\SystemApps\MicrosoftWindows.Client.CBS_cw5n1h2txyewy\TextInputHost.exe";
  foreach (string language in Loc.SupportedLanguages) {
   Loc.SetLanguage(language);
   Check(Interop.IsWindowsInputOverlay("Windows.UI.Core.CoreWindow", textInputHost, windows),
    "Win11 input surface classification is independent of UI language: " + language);
  }
  Check(!Interop.IsWindowsInputOverlay("Windows.UI.Core.CoreWindow", @"C:\Other\TextInputHost.exe", windows),
   "Unrelated fullscreen CoreWindow is not exempted");
  Check(!Interop.IsWindowsInputOverlay("OtherWindow", textInputHost, windows),
   "Unrelated window class is not exempted");
  IntPtr host = new IntPtr(1), other = new IntPtr(2);
  Check(Interop.InputOverlayHiddenOverride(true, false, host, false, host, false, host, false, host)==false, "Exact host coverage preserves previously visible widget");
  Check(Interop.InputOverlayHiddenOverride(true, true, host, false, host, false, host, false, host)==true, "Exact host coverage preserves previous fullscreen hide");
  Check(Interop.InputOverlayHiddenOverride(true, false, host, true, other, false, host, true, other)==false, "Mixed taskbar and input host samples preserve visible");
  Check(Interop.InputOverlayHiddenOverride(true, true, host, true, other, true, other, true, other)==true, "All physical taskbar hits preserve previous hidden state during input host");
  Check(Interop.InputOverlayHiddenOverride(true, false, host, false, other, false, host, true, other)==null, "Unrelated coverage uses normal fullscreen rule");
  Check(Interop.InputOverlayHiddenOverride(false, false, host, false, host, false, host, false, host)==null, "Unrelated foreground uses normal coverage rule");
  Check(Interop.InputOverlayHiddenOverride(true, false, IntPtr.Zero, false, IntPtr.Zero, false, IntPtr.Zero, false, IntPtr.Zero)==null, "Missing windows cannot exempt coverage");
  const string shellClass="Shell_InputSwitchDismissOverlay", explorer=@"C:\Windows\explorer.exe";
  Check(Interop.IsWindowsInputOverlay(shellClass, explorer, windows), "Exact Windows Explorer input dismiss overlay");
  Check(!Interop.IsWindowsInputOverlay(shellClass, @"D:\Other\explorer.exe", windows), "Forged overlay path rejected");
  Check(!Interop.IsWindowsInputOverlay("Shell_TrayWnd", explorer, windows), "Other Explorer class rejected");
  Check(!Interop.IsWindowsInputOverlay(shellClass, textInputHost, windows), "Overlay class on wrong process rejected");
  Check(Interop.IsShellInputDismissOwner(7676,7676,true), "Same monitor overlay owned by actual taskbar Explorer PID");
  Check(!Interop.IsShellInputDismissOwner(7676,7676,false), "Off-monitor overlay rejected");
  Check(!Interop.IsShellInputDismissOwner(7677,7676,true), "Other Explorer process rejected");
  Check(!Interop.IsShellInputDismissOwner(0,0,true), "Unavailable process identity rejected");
  Check(Interop.ShellInputDismissHiddenOverride(false, false, true, false, true, false, true)==false,
   "All sampled roots exact dismiss overlay, unrelated foreground, visible remains visible");
  Check(Interop.ShellInputDismissHiddenOverride(true, false, true, false, true, false, true)==true,
   "All sampled roots exact dismiss overlay, unrelated foreground, hidden remains hidden");
  Check(Interop.ShellInputDismissHiddenOverride(false, true, false, false, true, true, false)==false,
   "Taskbar and exact overlay mixed sample preserves visible");
  Check(Interop.ShellInputDismissHiddenOverride(false, false, false, false, true, true, false)==null,
   "Unrelated or off-monitor sample leaves normal coverage policy active");
  Check(Interop.ShellInputDismissHiddenOverride(false, true, false, true, false, true, false)==null,
   "No exact overlay leaves normal policy active");
  const string topLevelClass="Shell_InputSwitchTopLevelWindow";
  bool topLevel=Interop.IsWindowsInputOverlay(topLevelClass, explorer, windows);
  bool dismiss=Interop.IsWindowsInputOverlay(shellClass, explorer, windows);
  Check(topLevel,"Exact initial Explorer switcher class accepted");
  Check(!Interop.IsWindowsInputOverlay(topLevelClass,@"C:\Other\explorer.exe",windows),"Initial switcher wrong image rejected");
  Check(!Interop.IsWindowsInputOverlay("Shell_InputSwitchOtherWindow",explorer,windows),"Unrelated prefix-matching Explorer class rejected");
  foreach (bool initiallyHidden in new[] {false,true}) {
   // Fixture follows the observed taskbar -> top-level -> dismiss -> taskbar sequence.
   // Where the override is absent the ordinary foreground policy supplies the result.
   bool previous=initiallyHidden;
   bool? normal=Interop.ShellInputDismissHiddenOverride(previous,true,false,true,false,true,false);
   Check(normal==null,"Normal taskbar delegates to base policy");
   previous=normal??initiallyHidden;
   previous=Interop.ShellInputDismissHiddenOverride(previous,false,topLevel,false,topLevel,false,topLevel)??!initiallyHidden;
   Check(previous==initiallyHidden,"Initial switcher preserves visibility state: "+initiallyHidden);
   previous=Interop.ShellInputDismissHiddenOverride(previous,false,dismiss,false,dismiss,false,dismiss)??!initiallyHidden;
   Check(previous==initiallyHidden,"Dismiss overlay retains state through transition: "+initiallyHidden);
   previous=Interop.ShellInputDismissHiddenOverride(previous,true,false,true,false,true,false)??initiallyHidden;
   Check(previous==initiallyHidden,"Return to normal uses base policy: "+initiallyHidden);
   Check(Interop.ShellInputDismissHiddenOverride(initiallyHidden,false,topLevel,false,dismiss,true,false)==initiallyHidden,
    "Mixed exact classes and physical taskbar preserve state: "+initiallyHidden);
   Check(Interop.ShellInputDismissHiddenOverride(initiallyHidden,false,topLevel,false,dismiss,false,dismiss)==initiallyHidden,
    "Observed mix of all three overlay roots preserves state: "+initiallyHidden);
  }
  Check(Interop.ShellInputDismissHiddenOverride(false,false,topLevel,false,dismiss,false,false)==null,
   "Mixed input surfaces and unrelated window do not exempt coverage");
  Run(false);Run(true);RunTabs(false);RunTabs(true);
 }
}
}
