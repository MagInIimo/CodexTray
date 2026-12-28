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
 [STAThread] static void Main(){
  try{Interop.SetProcessDpiAwarenessContext(Interop.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);}catch{}
  Run(false);Run(true);
 }
}
}
