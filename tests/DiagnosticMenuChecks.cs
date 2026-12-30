using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CodexTray {
    // No production entry point, no visible windows, no Save()/send(), no actual dialog or export.
    class DiagnosticMenuReview {
        static readonly string[,] labels = {
            {"en","Export diagnostic logs…","Support project","Exit"},
            {"ru","Выгрузить логи…","Поддержать проект","Выход"},
            {"uk","Вивантажити журнали…","Підтримати проєкт","Вийти"},
            {"es","Exportar registros de diagnóstico…","Apoyar proyecto","Salir"},
            {"pt-br","Exportar logs de diagnóstico…","Apoiar projeto","Sair"},
            {"de","Diagnoseprotokolle exportieren…","Projekt unterstützen","Beenden"},
            {"fr","Exporter les journaux de diagnostic…","Soutenir le projet","Quitter"}
        };
        static int checks;
        static void Check(bool success, string message) {
            if (!success) throw new Exception(message);
            checks++;
        }
        static readonly MethodInfo Build = typeof(WidgetWindow).GetMethod("BuildContextMenu",
            BindingFlags.Instance | BindingFlags.NonPublic);
        static void Drain() {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                new Action(delegate { frame.Continue = false; }));
            Dispatcher.PushFrame(frame);
        }
        static string Text(object item) {
            var mi = item as MenuItem;
            return mi == null ? null : mi.Header as string;
        }
        static void Case(int i, bool light, bool memoryOnly) {
            string lang=labels[i,0], expected=labels[i,1];
            string testCase=lang+(light?"/light":"/dark")+(memoryOnly?"/memory":"/enabled");
            Loc.SetLanguage(lang);
            // Construct a MemoryOnly window so the constructor does not load portrait/profile content.
            // Flip only the in-memory flag when testing the enabled branch; never show the fixture.
            var cfg=new AppConfig { MemoryOnly=true };
            var window=new WidgetWindow(cfg,light) { ShowActivated=false, Topmost=false, Opacity=0,
                Left=-4000, Top=-3000, IsHitTestVisible=false };
            int diagnostics=0,unexpected=0;
            window.ExportDiagnosticsRequested+=delegate { diagnostics++; };
            window.ExitRequested+=delegate { unexpected++; };
            window.SupportRequested+=delegate { unexpected++; };
            window.ContinueNowRequested+=delegate { unexpected++; };
            window.SettingsChanged+=delegate { unexpected++; };
            try {
                cfg.MemoryOnly=memoryOnly;
                var menu=(ContextMenu)Build.Invoke(window,null);
                int seen=0,index=-1;
                for(int j=0;j<menu.Items.Count;j++)if(Text(menu.Items[j])==expected){index=j;seen++;}
                Check(seen==1, testCase+" one exact localized export label");
                Check(index==menu.Items.Count-3, testCase+" export placed just before final separator and Exit");
                Check(Text(menu.Items[index-1])==labels[i,2] && menu.Items[index+1] is Separator &&
                    Text(menu.Items[index+2])==labels[i,3],testCase+" support/export/separator/exit order");
                var item=(MenuItem)menu.Items[index];
                Check(item.IsEnabled==!memoryOnly, testCase+" IsEnabled correct");
                Check(!item.IsCheckable && !item.IsChecked && !item.HasItems,testCase+" plain action item");
                Check(diagnostics==0&&unexpected==0,testCase+" building menu had no action side effects");
                // Real WPF MenuItemAutomationPeer routes through the native control click command.
                // Disabled items must refuse invoking; enabled items should reach our inert callback once.
                var peer=new MenuItemAutomationPeer(item);
                var invoke=(IInvokeProvider)peer.GetPattern(PatternInterface.Invoke);
                if(memoryOnly) {
                    if(invoke!=null) {
                        bool refused=false;
                        try { invoke.Invoke(); } catch(ElementNotEnabledException) { refused=true; }
                        Check(refused,testCase+" WPF UIA rejects disabled item");
                    } else Check(true,testCase+" WPF UIA has no Invoke for disabled item");
                    Drain();
                    Check(diagnostics==0&&unexpected==0,testCase+" disabled action had no callback");
                } else {
                    Check(invoke!=null,testCase+" real WPF Invoke pattern");
                    invoke.Invoke();
                    Drain();
                    Check(diagnostics==1&&unexpected==0,testCase+" exactly one inert export callback, no settings/exit/support/continue");
                }
            } finally { cfg.MemoryOnly=true; window.Close(); }
            Console.WriteLine("PASS "+testCase);
        }
        [STAThread] static void Main() {
            var all=Loc.SupportedLanguages;
            Check(all.Length==labels.GetLength(0),"all locales enumerated");
            for(int i=0;i<all.Length;i++) {
                Check(all[i]==labels[i,0],"locale ordering");
                foreach(bool light in new[]{false,true}) foreach(bool memory in new[]{true,false})
                    Case(i,light,memory);
            }
            Console.WriteLine("PASS "+checks+" checks; all 7 locales x 2 themes x 2 modes; no production app launched.");
        }
    }
}