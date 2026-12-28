using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Microsoft.Win32;

namespace CodexTray
{
    public static class SelfSetup
    {
        private const string UninstallRegPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\CodexTray";

        public static string GetInstallDir()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "CodexTray");
        }

        public static string GetInstalledExePath()
        {
            return Path.Combine(GetInstallDir(), "CodexTray.exe");
        }

        public static string GetStartMenuShortcutPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                "CodexTray.lnk");
        }

        public static bool IsRunningFromInstallDir()
        {
            try
            {
                string curExe = Path.GetFullPath(Process.GetCurrentProcess().MainModule.FileName).TrimEnd('\\');
                string instExe = Path.GetFullPath(GetInstalledExePath()).TrimEnd('\\');
                return string.Equals(curExe, instExe, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static bool NeedsSelfInstall()
        {
            return !IsRunningFromInstallDir();
        }

        public static int RunInstallSilent()
        {
            try
            {
                string installDir = GetInstallDir();
                string destExe = GetInstalledExePath();
                string srcExe = Process.GetCurrentProcess().MainModule.FileName;
                int myPid = Process.GetCurrentProcess().Id;

                StopOtherInstances(myPid);

                if (!Directory.Exists(installDir))
                    Directory.CreateDirectory(installDir);

                if (!string.Equals(
                    Path.GetFullPath(srcExe).TrimEnd('\\'),
                    Path.GetFullPath(destExe).TrimEnd('\\'),
                    StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(srcExe, destExe, true);
                }

                Interop.SetAutostartForExe(destExe, true);
                CreateStartMenuShortcut(destExe, installDir);
                RegisterUninstallEntry(destExe, installDir);

                ProcessStartInfo psi = new ProcessStartInfo(destExe);
                psi.WorkingDirectory = installDir;
                psi.UseShellExecute = true;
                Process.Start(psi);
                return 0;
            }
            catch
            {
                return 1;
            }
        }

        public static int RunSetupGui()
        {
            bool doAutostart = true;
            if (!ShowSetupConsentDialog(out doAutostart))
                return 0;

            string setupError = null;
            bool launchedInstalled = false;

            Window win = new Window();
            win.Title = Loc.T("Установка CodexTray", "CodexTray Setup");
            win.Width = 368;
            win.Height = 148;
            win.WindowStyle = WindowStyle.None;
            win.AllowsTransparency = true;
            win.Background = Brushes.Transparent;
            win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            win.ResizeMode = ResizeMode.NoResize;
            win.Topmost = true;
            win.ShowInTaskbar = true;

            Border outer = MakeDialogOuter();
            StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            sp.Children.Add(new TextBlock
            {
                Text = Loc.T("CodexTray — установка", "CodexTray — Setup"),
                FontFamily = Theme.DisplayFont,
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xF3, 0xF4, 0xF6)),
                Margin = new Thickness(0, 0, 0, 6)
            });

            TextBlock status = new TextBlock
            {
                Text = Loc.T("Подготовка…", "Preparing…"),
                FontFamily = Theme.UiFont,
                FontSize = 12.0,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xA6, 0xAD, 0xBA)),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 12)
            };
            sp.Children.Add(status);

            sp.Children.Add(new ProgressBar
            {
                Height = 4,
                IsIndeterminate = true,
                BorderThickness = new Thickness(0),
                Background = Theme.FreezeBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                Foreground = Theme.FreezeBrush(Color.FromRgb(0x38, 0xBD, 0xF8))
            });

            outer.Child = sp;
            win.Content = outer;

            Action<string> setStatus = delegate(string msg)
            {
                win.Dispatcher.BeginInvoke(new Action(delegate { status.Text = msg; }));
            };

            win.Loaded += delegate
            {
                Thread worker = new Thread(delegate()
                {
                    try
                    {
                        string installDir = GetInstallDir();
                        string destExe = GetInstalledExePath();
                        string srcExe = Process.GetCurrentProcess().MainModule.FileName;
                        int myPid = Process.GetCurrentProcess().Id;

                        setStatus(Loc.T("Остановка предыдущей версии…", "Stopping previous version…"));
                        StopOtherInstances(myPid);

                        setStatus(Loc.T("Копирование файлов…", "Copying files…"));
                        if (!Directory.Exists(installDir))
                            Directory.CreateDirectory(installDir);

                        if (!string.Equals(
                            Path.GetFullPath(srcExe).TrimEnd('\\'),
                            Path.GetFullPath(destExe).TrimEnd('\\'),
                            StringComparison.OrdinalIgnoreCase))
                        {
                            File.Copy(srcExe, destExe, true);
                        }

                        setStatus(Loc.T("Настройка автозапуска…", "Configuring autostart…"));
                        Interop.SetAutostartForExe(destExe, doAutostart);

                        setStatus(Loc.T("Создание ярлыка и записи в «Приложения»…", "Creating Start Menu shortcut & uninstall entry…"));
                        CreateStartMenuShortcut(destExe, installDir);
                        RegisterUninstallEntry(destExe, installDir);

                        setStatus(Loc.T("Запуск CodexTray…", "Starting CodexTray…"));
                        ProcessStartInfo startInstalled = new ProcessStartInfo(destExe);
                        startInstalled.WorkingDirectory = installDir;
                        startInstalled.UseShellExecute = true;
                        Process.Start(startInstalled);
                        launchedInstalled = true;

                        Thread.Sleep(350);
                    }
                    catch (Exception ex)
                    {
                        setupError = ex.Message;
                    }
                    finally
                    {
                        win.Dispatcher.BeginInvoke(new Action(delegate { win.Close(); }));
                    }
                });
                worker.IsBackground = true;
                worker.Start();
            };

            win.ShowDialog();

            if (!string.IsNullOrEmpty(setupError))
            {
                MessageBox.Show(
                    Loc.T("Не удалось завершить установку CodexTray:\n\n", "Failed to complete CodexTray setup:\n\n") + setupError,
                    "CodexTray",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return 1;
            }

            return launchedInstalled ? 0 : 1;
        }

        private static bool ShowSetupConsentDialog(out bool doAutostart)
        {
            doAutostart = true;
            bool accepted = false;
            string ver = UpdateChecker.GetCurrentVersionString();

            Window dlg = new Window();
            dlg.Title = Loc.T("Установка CodexTray", "CodexTray Setup");
            dlg.Width = 420;
            dlg.SizeToContent = SizeToContent.Height;
            dlg.WindowStyle = WindowStyle.None;
            dlg.AllowsTransparency = true;
            dlg.Background = Brushes.Transparent;
            dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dlg.ResizeMode = ResizeMode.NoResize;
            dlg.Topmost = true;
            dlg.ShowInTaskbar = true;

            Border outer = MakeDialogOuter();
            StackPanel sp = new StackPanel();

            sp.Children.Add(new TextBlock
            {
                Text = string.Format(Loc.T("Установка CodexTray v{0}", "CodexTray v{0} Setup", "Встановлення CodexTray v{0}"), ver),
                FontFamily = Theme.DisplayFont,
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xF3, 0xF4, 0xF6)),
                Margin = new Thickness(0, 0, 0, 6)
            });

            sp.Children.Add(new TextBlock
            {
                Text = Loc.T(
                    "Программа установится в %LOCALAPPDATA%\\Programs\\CodexTray\\, появится в поиске и меню «Пуск», а также в «Установленных приложениях» Windows. Права администратора не нужны — после установки файл из «Загрузок» можно удалить.",
                    "Installs to %LOCALAPPDATA%\\Programs\\CodexTray\\, adds a Start Menu shortcut (visible in Windows Search) and an Installed apps entry. No admin rights required — you can delete the downloaded file afterwards."),
                FontFamily = Theme.UiFont,
                FontSize = 12.0,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xB4, 0xBA, 0xC6)),
                Margin = new Thickness(0, 0, 0, 12)
            });

            CheckBox cbAuto = new CheckBox
            {
                Content = Loc.T("Запускать при входе в Windows", "Launch at Windows login"),
                IsChecked = true,
                FontFamily = Theme.UiFont,
                FontSize = 12.0,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xE5, 0xE7, 0xEB)),
                Margin = new Thickness(0, 0, 0, 8)
            };
            sp.Children.Add(cbAuto);

            sp.Children.Add(new TextBlock
            {
                Text = Loc.T("Исходный код открыт: github.com/MagInIimo/CodexTray", "Open source: github.com/MagInIimo/CodexTray"),
                FontFamily = Theme.UiFont,
                FontSize = 10.5,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0x8B, 0x92, 0xA0)),
                Margin = new Thickness(0, 2, 0, 14)
            });

            Grid btns = new Grid();
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button cancelBtn = MakeDialogButton(Loc.T("Отмена", "Cancel"), false);
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += delegate { dlg.Close(); };
            Grid.SetColumn(cancelBtn, 1);
            btns.Children.Add(cancelBtn);

            Button okBtn = MakeDialogButton(Loc.T("Установить", "Install"), true);
            okBtn.Click += delegate { accepted = true; dlg.Close(); };
            Grid.SetColumn(okBtn, 2);
            btns.Children.Add(okBtn);

            sp.Children.Add(btns);
            outer.Child = sp;
            dlg.Content = outer;

            dlg.Loaded += delegate { dlg.Activate(); };
            dlg.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) dlg.Close(); };
            dlg.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { dlg.DragMove(); } catch { }
                }
            };

            dlg.ShowDialog();
            doAutostart = (cbAuto.IsChecked == true);
            return accepted;
        }

        private static bool ShowUninstallConfirmDialog(out bool removeConfig)
        {
            removeConfig = false;
            bool confirmed = false;

            Window dlg = new Window();
            dlg.Title = Loc.T("Удаление CodexTray", "Uninstall CodexTray");
            dlg.Width = 408;
            dlg.SizeToContent = SizeToContent.Height;
            dlg.WindowStyle = WindowStyle.None;
            dlg.AllowsTransparency = true;
            dlg.Background = Brushes.Transparent;
            dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dlg.ResizeMode = ResizeMode.NoResize;
            dlg.Topmost = true;
            dlg.ShowInTaskbar = true;

            Border outer = MakeDialogOuter();
            StackPanel sp = new StackPanel();

            sp.Children.Add(new TextBlock
            {
                Text = Loc.T("Удалить CodexTray?", "Uninstall CodexTray?"),
                FontFamily = Theme.DisplayFont,
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xF3, 0xF4, 0xF6)),
                Margin = new Thickness(0, 0, 0, 6)
            });

            sp.Children.Add(new TextBlock
            {
                Text = Loc.T(
                    "CodexTray будет удалён из системы, меню «Пуск», «Установленных приложений» и автозапуска.",
                    "CodexTray will be removed from your PC, Start Menu, Installed apps, and startup."),
                FontFamily = Theme.UiFont,
                FontSize = 12.0,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xB4, 0xBA, 0xC6)),
                Margin = new Thickness(0, 0, 0, 12)
            });

            CheckBox cbCfg = new CheckBox
            {
                Content = Loc.T("Также удалить настройки (%APPDATA%\\CodexTray)", "Also remove settings (%APPDATA%\\CodexTray)"),
                IsChecked = false,
                FontFamily = Theme.UiFont,
                FontSize = 11.5,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xD1, 0xD5, 0xDB)),
                Margin = new Thickness(0, 0, 0, 14)
            };
            sp.Children.Add(cbCfg);

            Grid btns = new Grid();
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button cancelBtn = MakeDialogButton(Loc.T("Отмена", "Cancel"), false);
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += delegate { dlg.Close(); };
            Grid.SetColumn(cancelBtn, 1);
            btns.Children.Add(cancelBtn);

            Button okBtn = MakeDialogButton(Loc.T("Удалить", "Uninstall"), true);
            okBtn.Background = Theme.FreezeBrush(Color.FromRgb(0xDC, 0x26, 0x26));
            okBtn.Click += delegate { confirmed = true; dlg.Close(); };
            Grid.SetColumn(okBtn, 2);
            btns.Children.Add(okBtn);

            sp.Children.Add(btns);
            outer.Child = sp;
            dlg.Content = outer;
            dlg.Loaded += delegate { dlg.Activate(); };
            dlg.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) dlg.Close(); };
            dlg.ShowDialog();

            removeConfig = (cbCfg.IsChecked == true);
            return confirmed;
        }

        public static void UninstallAndExit(Action shutdownCallback)
        {
            bool removeConfig;
            if (!ShowUninstallConfirmDialog(out removeConfig)) return;

            StopOtherInstances(Process.GetCurrentProcess().Id);
            Interop.RemoveStartupRegistryEntries();
            RemoveShortcutAndUninstallEntry();

            string installDir = GetInstallDir();
            string cfgDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CodexTray");
            try
            {
                string cmdArgs = "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + installDir + "\"";
                if (removeConfig)
                    cmdArgs += " & rmdir /s /q \"" + cfgDir + "\"";
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", cmdArgs);
                psi.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch { }

            if (shutdownCallback != null) shutdownCallback();
        }

        private static void StopOtherInstances(int myPid)
        {
            try
            {
                EventWaitHandle ev;
                if (EventWaitHandle.TryOpenExisting("Local\\CodexTray_ExitSignal_v1", out ev))
                {
                    ev.Set();
                    ev.Close();
                }
            }
            catch { }

            Thread.Sleep(450);

            try
            {
                Process[] procs = Process.GetProcessesByName("CodexTray");
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        if (procs[i].Id != myPid)
                        {
                            procs[i].Kill();
                            procs[i].WaitForExit(2000);
                        }
                    }
                    catch { }
                    finally { procs[i].Dispose(); }
                }
            }
            catch { }
            Thread.Sleep(250);
        }

        private static void CreateStartMenuShortcut(string exePath, string workDir)
        {
            try
            {
                string lnkPath = GetStartMenuShortcutPath();
                string dir = Path.GetDirectoryName(lnkPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { exePath });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workDir });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { "Виджет лимитов и автопродолжения OpenAI Codex в панели задач" });
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { exePath + ",0" });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            catch { }
        }

        private static void RegisterUninstallEntry(string exePath, string installDir)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallRegPath))
                {
                    if (key == null) return;
                    key.SetValue("DisplayName", "CodexTray");
                    key.SetValue("DisplayVersion", UpdateChecker.GetCurrentVersionString());
                    key.SetValue("Publisher", "MagInIimo");
                    key.SetValue("DisplayIcon", exePath + ",0");
                    key.SetValue("InstallLocation", installDir);
                    key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                    key.SetValue("UninstallString", "\"" + exePath + "\" --uninstall");
                    key.SetValue("URLInfoAbout", "https://github.com/MagInIimo/CodexTray");
                    key.SetValue("HelpLink", "https://github.com/MagInIimo/CodexTray");
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    try
                    {
                        long kb = Math.Max(150, new FileInfo(exePath).Length / 1024 + 20);
                        key.SetValue("EstimatedSize", (int)kb, RegistryValueKind.DWord);
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static void RemoveShortcutAndUninstallEntry()
        {
            try
            {
                string lnk = GetStartMenuShortcutPath();
                if (File.Exists(lnk)) File.Delete(lnk);
            }
            catch { }
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(UninstallRegPath, false);
            }
            catch { }
        }

        private static Border MakeDialogOuter()
        {
            return new Border
            {
                Margin = new Thickness(12),
                CornerRadius = new CornerRadius(12),
                Background = Theme.FreezeBrush(Color.FromRgb(0x1C, 0x1F, 0x26)),
                BorderBrush = Theme.FreezeBrush(Color.FromArgb(0x36, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(18, 16, 18, 16),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 18,
                    ShadowDepth = 4,
                    Opacity = 0.55,
                    Color = Colors.Black
                }
            };
        }

        private static Button MakeDialogButton(string text, bool accent)
        {
            Color bg = accent ? Color.FromRgb(0x02, 0x84, 0xC7) : Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF);
            Color hover = accent ? Color.FromRgb(0x03, 0x98, 0xE2) : Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF);

            Button btn = new Button
            {
                Content = text,
                FontFamily = Theme.UiFont,
                FontSize = 12.0,
                FontWeight = accent ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xF3, 0xF4, 0xF6)),
                Background = Theme.FreezeBrush(bg),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(16, 7, 16, 7),
                Cursor = Cursors.Hand
            };

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger tr = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
            tr.Setters.Add(new Setter(Border.BackgroundProperty, Theme.FreezeBrush(hover), "bd"));
            tpl.Triggers.Add(tr);
            btn.Template = tpl;
            return btn;
        }
    }
}
