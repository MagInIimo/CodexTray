using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace CodexTray
{
    internal static class NativeLatencyChecks
    {
        private static readonly string[] Values={"","Работайте с Codex","Work with Codex","Працюйте разом із Codex","Працюйте разом з Codex","Працюйте з Codex","Trabaja con Codex","Trabalhe com o Codex","Mit Codex arbeiten","Travailler avec Codex","fixture actual draft","Work with Codex plus text","\n"};
        private static bool Same(AutomationElement a,AutomationElement b){return Automation.Compare(a,b);}
        private static bool Previous(AutomationElement root,AutomationElement edit,bool blank)
        {
            for(int i=0;i<(blank?10:1);i++)
            {
                var matches=root.FindAll(TreeScope.Descendants,new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit),new PropertyCondition(ValuePatternIdentifiers.ValueProperty,Values[i])));
                foreach(AutomationElement m in matches)if(Same(m,edit))return true;
            }
            return false;
        }
        [STAThread] public static int Main()
        {
            int result=1;
            var app=new Application();
            var win=new Window{Title="CodexTray isolated native condition checks",Left=-4000,Top=-3000,Width=550,Height=650,ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual};
            var panel=new StackPanel();
            for(int i=0;i<Values.Length;i++){var edit=new TextBox{Text=Values[i],Height=30};AutomationProperties.SetAutomationId(edit,"fixture-"+i);panel.Children.Add(edit);}
            win.Content=panel;
            win.Loaded+=delegate
            {
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};
                timer.Tick+=delegate
                {
                    timer.Stop();IntPtr hwnd=new WindowInteropHelper(win).Handle;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try
                        {
                            var root=AutomationElement.FromHandle(hwnd);
                            var edits=new AutomationElement[Values.Length];
                            for(int i=0;i<Values.Length;i++){edits[i]=root.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"fixture-"+i));if(edits[i]==null)throw new Exception("Missing fixture edit "+i);}
                            for(int i=0;i<Values.Length;i++)foreach(bool structural in new[]{false,true})
                            {
                                bool prior=Previous(root,edits[i],structural);
                                bool fast=DraftTransport.ProviderValueMatchesBlank(root,edits[i],structural);
                                if(prior!=fast)throw new Exception("Changed blank detection for fixture "+i+" structural="+structural);
                                if(i==10&&fast)throw new Exception("Draft unexpectedly blank");
                            }
                            var chosen=edits[9]; // final localized label: previous path walks ten times
                            var watch=Stopwatch.StartNew();
                            for(int i=0;i<10;i++)if(!Previous(root,chosen,true))throw new Exception("Old label unrecognized");
                            long priorMs=watch.ElapsedMilliseconds;watch.Restart();
                            for(int i=0;i<10;i++)if(!DraftTransport.ProviderValueMatchesBlank(root,chosen,true))throw new Exception("New label unrecognized");
                            Console.WriteLine("PASS 26 real UIA condition equivalence checks; exact target and nonblank preserved.");
                            Console.WriteLine("Ten repeated provider checks: sequential="+priorMs+"ms combined="+watch.ElapsedMilliseconds+"ms (isolated WPF native UIA, not live Codex latency)");
                            result=0;
                        }
                        catch(Exception e){Console.WriteLine("FAIL "+e.Message);}
                        finally{win.Dispatcher.BeginInvoke(new Action(delegate{win.Close();}));}
                    });
                };timer.Start();
            };
            app.Run(win);
            return result;
        }
    }
}
