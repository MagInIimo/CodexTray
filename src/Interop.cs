using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace CodexTray
{
    public static class Interop
    {
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;
        public const int WS_CAPTION = 0x00C00000;
        public const int WS_THICKFRAME = 0x00040000;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_EX_TOPMOST = 0x00000008;

        public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        public const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
        public const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
        public const uint EVENT_OBJECT_SHOW = 0x8002;
        public const uint EVENT_OBJECT_REORDER = 0x8004;
        public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        public const uint EVENT_OBJECT_CLOAKED = 0x8017;
        public const uint EVENT_OBJECT_UNCLOAKED = 0x8018;
        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
        public const int DOCK_PROP_BIAS = 0x10000;
        public const string PROP_TEMPTRAY_LEFT = "TempTray_DockLeftPx";
        public const string PROP_TEMPTRAY_TRAY_LEFT = "TempTray_DockTrayLeftPx";
        public const string MSG_TEMPTRAY_UPDATED = "TempTray_DockUpdated_v1";
        private const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;
        private const int DWMWA_CLOAKED = 14;
        private const uint GA_ROOT = 2;
        private const int MONITOR_DEFAULTTOPRIMARY = 1;
        public const uint GW_HWNDPREV = 3;

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint SWP_HIDEWINDOW = 0x0080;
        public const uint SWP_FRAMECHANGED = 0x0020;

        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int MA_NOACTIVATE = 3;
        public const int WM_DISPLAYCHANGE = 0x007E;
        public const int WM_SETTINGCHANGE = 0x001A;
        public const int WM_DPICHANGED = 0x02E0;

        public const int VK_LBUTTON = 0x01;
        public const int VK_RBUTTON = 0x02;
        public const int VK_MBUTTON = 0x04;
        public const int VK_RETURN = 0x0D;
        public const int VK_CONTROL = 0x11;
        public const int VK_MENU = 0x12;
        public const int VK_ESCAPE = 0x1B;
        public const int VK_V = 0x56;

        public const int SW_MINIMIZE = 6;
        public const int SW_RESTORE = 9;
        private const uint CF_UNICODETEXT = 13;
        private const uint GMEM_MOVEABLE = 0x0002;
        private const uint INPUT_MOUSE = 0;
        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_UNICODE = 0x0004;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;

        private const string RunKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupApprovedPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        private const string AppRunName = "CodexTray";

        public delegate void WinEventDelegate(
            IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left; public int Top; public int Right; public int Bottom;
            public int Width { get { return Right - Left; } }
            public int Height { get { return Bottom - Top; } }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx; public int dy; public uint mouseData;
            public uint dwFlags; public uint time; public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk; public ushort wScan; public uint dwFlags;
            public uint time; public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public INPUTUNION u;
        }

        private enum QUERY_USER_NOTIFICATION_STATE
        {
            QUNS_NOT_PRESENT = 1,
            QUNS_BUSY = 2,
            QUNS_RUNNING_D3D_FULL_SCREEN = 3,
            QUNS_PRESENTATION_MODE = 4,
            QUNS_ACCEPTS_NOTIFICATIONS = 5,
            QUNS_QUIET_TIME = 6,
            QUNS_APP = 7
        }

        private static readonly StringBuilder _clsBuf = new StringBuilder(128);
        private static IntPtr _lastFullscreenHwnd = IntPtr.Zero;
        private static IntPtr _cachedTempTrayHwnd = IntPtr.Zero;
        private static int _cachedTempTrayLeft = -1;

        public static int FindTempTrayLeftIfOverlapping(RECT taskbarRect, int trayLeft)
        {
            // Shared dock contract with TempTray v1.0.3+:
            // Read TempTray's published target coordinates via GetPropW (+0x10000 bias so 0 = absent),
            // even while TempTray is hidden or still at (130, 130) during startup in fullscreen!
            // Compensate immediately if TrayNotifyWnd shifts before TempTray recalculates.
            int bestLeft = trayLeft;
            bool foundAny = false;
            try
            {
                EnumWindows(delegate(IntPtr h, IntPtr lp)
                {
                    StringBuilder sb = new StringBuilder(64);
                    GetWindowText(h, sb, sb.Capacity);
                    if (sb.ToString() != "TempTray") return true;

                    long rawLeft = GetProp(h, PROP_TEMPTRAY_LEFT).ToInt64();
                    long rawTray = GetProp(h, PROP_TEMPTRAY_TRAY_LEFT).ToInt64();
                    if (rawLeft != 0 && rawTray != 0)
                    {
                        int dockLeft = (int)(rawLeft - DOCK_PROP_BIAS);
                        int dockTray = (int)(rawTray - DOCK_PROP_BIAS);
                        int effectiveLeft = dockLeft + (trayLeft - dockTray);
                        if (effectiveLeft > taskbarRect.Left + 200 && effectiveLeft < bestLeft)
                        {
                            bestLeft = effectiveLeft;
                            _cachedTempTrayHwnd = h;
                            _cachedTempTrayLeft = effectiveLeft;
                            foundAny = true;
                        }
                        return true;
                    }

                    // Fallback for older TempTray versions without dock properties
                    RECT r;
                    if (GetWindowRect(h, out r) &&
                        r.Width > 20 && r.Height > 16 && r.Height <= 60 &&
                        r.Top >= taskbarRect.Top - 10 && r.Bottom <= taskbarRect.Bottom + 10)
                    {
                        if (r.Left > taskbarRect.Left + 200 && r.Left < bestLeft)
                        {
                            bestLeft = r.Left;
                            _cachedTempTrayHwnd = h;
                            _cachedTempTrayLeft = r.Left;
                            foundAny = true;
                        }
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }

            if (!foundAny && _cachedTempTrayHwnd != IntPtr.Zero)
            {
                if (IsWindow(_cachedTempTrayHwnd) && _cachedTempTrayLeft > taskbarRect.Left + 200 && _cachedTempTrayLeft < trayLeft)
                    return _cachedTempTrayLeft;
                _cachedTempTrayHwnd = IntPtr.Zero;
                _cachedTempTrayLeft = -1;
            }
            return bestLeft;
        }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT point);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        public static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr dpiFlag);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(
            uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
            WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetProp(IntPtr hWnd, string lpString);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE pquns);

        [DllImport("user32.dll")]
        private static extern bool OpenClipboard(IntPtr hWndNewOwner);

        [DllImport("user32.dll")]
        private static extern bool CloseClipboard();

        [DllImport("user32.dll")]
        private static extern bool EmptyClipboard();

        [DllImport("user32.dll")]
        private static extern IntPtr GetClipboardData(uint uFormat);

        [DllImport("user32.dll")]
        private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalLock(IntPtr hMem);

        [DllImport("kernel32.dll")]
        private static extern bool GlobalUnlock(IntPtr hMem);

        [DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

        public static void TrimWorkingSet()
        {
            try { SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, new IntPtr(-1), new IntPtr(-1)); } catch { }
        }

        public static void ApplyToolWindowStyles(IntPtr hwnd)
        {
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            exStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
            // Disable DWM show/hide/resize transition animations so the pill snaps crisply with zero wobble
            try
            {
                int disable = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref disable, sizeof(int));
            }
            catch { }
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        }

        public static bool IsSystemLightTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("SystemUsesLightTheme");
                        if (v != null) return Convert.ToInt32(v) != 0;
                    }
                }
            }
            catch { }
            return false;
        }

        public static double GetTaskbarDpiScale(IntPtr taskbarHwnd)
        {
            try
            {
                if (taskbarHwnd != IntPtr.Zero)
                {
                    uint dpi = GetDpiForWindow(taskbarHwnd);
                    if (dpi >= 72 && dpi <= 480) return dpi / 96.0;
                }
            }
            catch { }
            return 1.0;
        }

        public static bool TryGetTaskbarAnchors(out IntPtr taskbarHwnd, out RECT taskbarRect, out RECT trayRect)
        {
            taskbarHwnd = FindWindow("Shell_TrayWnd", null);
            taskbarRect = new RECT();
            trayRect = new RECT();
            if (taskbarHwnd == IntPtr.Zero || !IsWindowVisible(taskbarHwnd)) return false;
            if (!GetWindowRect(taskbarHwnd, out taskbarRect)) return false;
            if (taskbarRect.Width <= 0 || taskbarRect.Height <= 0) return false;

            IntPtr trayHwnd = FindWindowEx(taskbarHwnd, IntPtr.Zero, "TrayNotifyWnd", null);
            if (trayHwnd == IntPtr.Zero || !GetWindowRect(trayHwnd, out trayRect) || trayRect.Left <= taskbarRect.Left)
            {
                trayRect.Left = taskbarRect.Right - (int)(300 * GetTaskbarDpiScale(taskbarHwnd));
                trayRect.Top = taskbarRect.Top;
                trayRect.Right = taskbarRect.Right;
                trayRect.Bottom = taskbarRect.Bottom;
            }
            return true;
        }

        private static bool IsWindowCloaked(IntPtr hwnd)
        {
            try
            {
                int cloaked = 0;
                if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0)
                    return cloaked != 0;
            }
            catch { }
            return false;
        }

        public static bool IsScreenshotOverlay(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            try
            {
                StringBuilder cls = new StringBuilder(128);
                GetClassName(hwnd, cls, cls.Capacity);
                string cn = cls.ToString();
                if (cn.StartsWith("ScreenClipping", StringComparison.OrdinalIgnoreCase)) return true;
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return false;
                using (Process p = Process.GetProcessById((int)pid))
                {
                    string pn = (p.ProcessName ?? "").ToLowerInvariant();
                    return pn == "screenclippinghost" || pn == "snippingtool" || pn == "sharex" ||
                           pn == "lightshot" || pn == "greenshot" || pn == "flameshot";
                }
            }
            catch { return false; }
        }

        private static bool IsStartOrSearchShellHost(IntPtr hwnd)
        {
            try
            {
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return false;
                using (Process p = Process.GetProcessById((int)pid))
                {
                    string pn = (p.ProcessName ?? "").ToLowerInvariant();
                    return pn == "startmenuexperiencehost" || pn == "searchhost" || pn == "searchapp" || pn == "shellexperiencehost";
                }
            }
            catch { return false; }
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder image, ref int length);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        private static bool IsShellInputSwitcherClass(string className)
        {
            return className == "Shell_InputSwitchDismissOverlay" ||
                   className == "Shell_InputSwitchTopLevelWindow";
        }

        internal static bool IsWindowsInputOverlay(string className, string imagePath, string windowsDirectory)
        {
            if (string.IsNullOrEmpty(windowsDirectory)) return false;
            string expected;
            if (className == "Windows.UI.Core.CoreWindow")
                expected = System.IO.Path.Combine(windowsDirectory, "SystemApps",
                    "MicrosoftWindows.Client.CBS_cw5n1h2txyewy", "TextInputHost.exe");
            else if (IsShellInputSwitcherClass(className))
                expected = System.IO.Path.Combine(windowsDirectory, "explorer.exe");
            else return false;
            return string.Equals(imagePath, expected, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsWindowsInputOverlay(IntPtr hwnd, string className)
        {
            if (className != "Windows.UI.Core.CoreWindow" && !IsShellInputSwitcherClass(className)) return false;
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0) return false;
            IntPtr process = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
            if (process == IntPtr.Zero) return false;
            try
            {
                StringBuilder image = new StringBuilder(1024);
                int capacity = image.Capacity;
                return QueryFullProcessImageName(process, 0, image, ref capacity) &&
                    IsWindowsInputOverlay(className, image.ToString(), Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            }
            finally { CloseHandle(process); }
        }

        internal static bool IsShellInputDismissOwner(uint rootPid, uint taskbarPid, bool sameMonitor)
        {
            return sameMonitor && rootPid != 0 && rootPid == taskbarPid;
        }

        private static bool IsShellInputDismissOverlay(IntPtr root, IntPtr monitor, IntPtr taskbar)
        {
            if (root == IntPtr.Zero) return false;
            StringBuilder cls = new StringBuilder(64);
            GetClassName(root, cls, cls.Capacity);
            if (!IsShellInputSwitcherClass(cls.ToString())) return false;
            uint rootPid, taskbarPid;
            GetWindowThreadProcessId(root, out rootPid);
            GetWindowThreadProcessId(taskbar, out taskbarPid);
            return IsShellInputDismissOwner(rootPid, taskbarPid,
                MonitorFromWindow(root, MONITOR_DEFAULTTOPRIMARY) == monitor) &&
                IsWindowsInputOverlay(root, cls.ToString());
        }

        internal static bool? ShellInputDismissHiddenOverride(bool prevHidden,
            bool hitL, bool overlayL, bool hitM, bool overlayM, bool hitR, bool overlayR)
        {
            if (!(overlayL || overlayM || overlayR)) return null;
            if (!(hitL || overlayL) || !(hitM || overlayM) || !(hitR || overlayR)) return null;
            return prevHidden;
        }

        private static bool IsDesktopOnlyClass(string clsName)
        {
            if (string.IsNullOrEmpty(clsName)) return false;
            return clsName == "Progman" || clsName == "WorkerW" ||
                   clsName == "Shell_TrayWnd" || clsName == "Shell_SecondaryTrayWnd" ||
                   clsName == "MultitaskingViewFrame" || clsName == "TaskListThumbnailWnd";
        }

        internal static bool? InputOverlayHiddenOverride(bool exactSameMonitorHost, bool prevHidden, IntPtr foreground,
            bool hitL, IntPtr rootL, bool hitM, IntPtr rootM, bool hitR, IntPtr rootR)
        {
            if (!exactSameMonitorHost || foreground == IntPtr.Zero) return null;
            // Do not mistake unrelated coverage for the transparent input surface.
            if (!(hitL || rootL == foreground) || !(hitM || rootM == foreground) ||
                !(hitR || rootR == foreground)) return null;
            return prevHidden;
        }

        private static bool IsPointOnTaskbar(int x, int y, IntPtr taskbarHwnd, uint ignorePid, out IntPtr root)
        {
            POINT pt; pt.X = x; pt.Y = y;
            IntPtr hit = WindowFromPoint(pt);
            root = hit == IntPtr.Zero ? IntPtr.Zero : GetAncestor(hit, GA_ROOT);
            if (hit == IntPtr.Zero) return false;
            uint pid;
            GetWindowThreadProcessId(hit, out pid);
            if (pid == ignorePid) return true;
            return root == taskbarHwnd;
        }

        public static bool IsTaskbarHiddenOrObscured(IntPtr taskbarHwnd, RECT taskbarRect, bool checkFullscreen, bool prevHidden, uint myPid, out bool isStartOverlay)
        {
            isStartOverlay = false;
            if (taskbarHwnd == IntPtr.Zero || !IsWindowVisible(taskbarHwnd)) return true;
            IntPtr hMon = MonitorFromWindow(taskbarHwnd, MONITOR_DEFAULTTOPRIMARY);
            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (!GetMonitorInfo(hMon, ref mi)) return false;

            if (taskbarRect.Top >= mi.rcMonitor.Bottom - 2 ||
                taskbarRect.Bottom <= mi.rcMonitor.Top + 2 ||
                taskbarRect.Left >= mi.rcMonitor.Right - 2 ||
                taskbarRect.Right <= mi.rcMonitor.Left + 2)
                return true;

            if (!checkFullscreen) return false;

            int midY = (taskbarRect.Top + taskbarRect.Bottom) / 2;
            int xL = taskbarRect.Left + Math.Min(80, Math.Max(12, taskbarRect.Width / 8));
            int xM = (taskbarRect.Left + taskbarRect.Right) / 2;
            int xR = taskbarRect.Right - Math.Min(28, Math.Max(10, taskbarRect.Width / 20));
            IntPtr rootL, rootM, rootR;
            bool hitL = IsPointOnTaskbar(xL, midY, taskbarHwnd, myPid, out rootL);
            bool hitM = IsPointOnTaskbar(xM, midY, taskbarHwnd, myPid, out rootM);
            bool hitR = IsPointOnTaskbar(xR, midY, taskbarHwnd, myPid, out rootR);
            // Explorer may place monitor-sized switcher and dismiss surfaces over the taskbar
            // while focus stays with the previously active app. Check sampled roots, not focus.
            bool overlayL = !hitL && IsShellInputDismissOverlay(rootL, hMon, taskbarHwnd);
            bool overlayM = !hitM && (rootM == rootL ? overlayL : IsShellInputDismissOverlay(rootM, hMon, taskbarHwnd));
            bool overlayR = !hitR && (rootR == rootL ? overlayL : rootR == rootM ? overlayM : IsShellInputDismissOverlay(rootR, hMon, taskbarHwnd));
            bool? shellHidden = ShellInputDismissHiddenOverride(prevHidden,
                hitL, overlayL, hitM, overlayM, hitR, overlayR);
            if (shellHidden.HasValue) return shellHidden.Value;

            IntPtr fg = GetForegroundWindow();
            _clsBuf.Length = 0;
            if (fg != IntPtr.Zero) GetClassName(fg, _clsBuf, _clsBuf.Capacity);
            string clsName = _clsBuf.ToString();

            // The input switcher uses a monitor-sized host even when the visible flyout is small.
            // Retain the previous state (including true fullscreen hide) and the cached fullscreen HWND.
            bool inputHost = fg != IntPtr.Zero && clsName == "Windows.UI.Core.CoreWindow" &&
                MonitorFromWindow(fg, MONITOR_DEFAULTTOPRIMARY) == hMon && IsWindowsInputOverlay(fg, clsName);
            bool? inputHidden = InputOverlayHiddenOverride(inputHost, prevHidden, fg,
                hitL, rootL, hitM, rootM, hitR, rootR);
            if (inputHidden.HasValue) return inputHidden.Value;
            if (!hitL && !hitM && !hitR) return true;
            if (fg == IntPtr.Zero) return prevHidden;
            if (fg == taskbarHwnd) { _lastFullscreenHwnd = IntPtr.Zero; return false; }

            uint fgPid;
            GetWindowThreadProcessId(fg, out fgPid);
            if (fgPid == myPid) return false;


            if (IsDesktopOnlyClass(clsName)) { _lastFullscreenHwnd = IntPtr.Zero; return false; }
            if ((clsName == "Windows.UI.Core.CoreWindow" || clsName == "XamlExplorerHostIslandWindow") && IsStartOrSearchShellHost(fg))
            {
                // User pressed Win / Search while the taskbar is physically visible — show in 0 ms!
                // Do NOT clear _lastFullscreenHwnd so closing Start Menu over a fullscreen game hides right back.
                isStartOverlay = true;
                return false;
            }

            if (!IsWindowVisible(fg) || IsIconic(fg) || IsWindowCloaked(fg)) return false;
            if (MonitorFromWindow(fg, MONITOR_DEFAULTTOPRIMARY) != hMon) return false;

            // Firefox/browser fullscreen exit: Shell_TrayWnd is already physically visible at all 3 points AND above fg
            // while fgRect is still shrinking for 1-2 frames — show immediately without blinking hidden!
            if (hitL && hitM && hitR && IsWindowAboveAnother(taskbarHwnd, fg))
            {
                _lastFullscreenHwnd = IntPtr.Zero;
                return false;
            }

            RECT fgRect;
            if (GetWindowRect(fg, out fgRect))
            {
                if (fgRect.Left <= mi.rcMonitor.Left + 2 &&
                    fgRect.Top <= mi.rcMonitor.Top + 2 &&
                    fgRect.Right >= mi.rcMonitor.Right - 2 &&
                    fgRect.Bottom >= mi.rcMonitor.Bottom - 2)
                {
                    _lastFullscreenHwnd = fg;
                    return true;
                }
            }

            QUERY_USER_NOTIFICATION_STATE state;
            if (SHQueryUserNotificationState(out state) == 0 &&
                state == QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN)
            {
                if (fg == _lastFullscreenHwnd) return true;
                if (clsName == "Windows.UI.Core.CoreWindow" || clsName == "ForegroundStaging") return prevHidden;
                int style = GetWindowLong(fg, GWL_STYLE);
                bool hasChrome = ((style & WS_CAPTION) == WS_CAPTION) || ((style & WS_THICKFRAME) == WS_THICKFRAME);
                if (!hasChrome) { _lastFullscreenHwnd = fg; return true; }
            }
            else
            {
                _lastFullscreenHwnd = IntPtr.Zero;
            }
            return false;
        }

        public static bool IsWindowAboveAnother(IntPtr hwndTop, IntPtr hwndBottom)
        {
            IntPtr cur = hwndBottom;
            for (int i = 0; i < 512 && cur != IntPtr.Zero; i++)
            {
                cur = GetWindow(cur, GW_HWNDPREV);
                if (cur == hwndTop) return true;
            }
            return false;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        public static bool DetectComposerPoint(IntPtr hwnd, out int screenX, out int screenY)
        {
            bool hasDraft;
            int sendX, sendY;
            return DetectComposerState(hwnd, out screenX, out screenY, out hasDraft, out sendX, out sendY);
        }

        public static bool DetectComposerState(IntPtr hwnd, out int inputX, out int inputY, out bool hasDraft, out int sendX, out int sendY)
        {
            hasDraft = false;
            sendX = 0;
            sendY = 0;
            RECT r;
            GetWindowRect(hwnd, out r);
            double scale = GetTaskbarDpiScale(hwnd);
            // DPI-scaled geometric fallback (works even if PrintWindow fails)
            inputX = r.Left + (int)Math.Round(r.Width * (r.Width > 760 ? 0.68 : 0.50));
            inputY = r.Bottom - (int)Math.Round(82 * scale);

            int w = r.Width;
            int h = r.Height;
            if (w < 300 || h < 260) return false;

            IntPtr winDc = IntPtr.Zero;
            IntPtr memDc = IntPtr.Zero;
            IntPtr bmp = IntPtr.Zero;
            IntPtr oldBmp = IntPtr.Zero;
            try
            {
                winDc = GetWindowDC(hwnd);
                memDc = CreateCompatibleDC(winDc);
                bmp = CreateCompatibleBitmap(winDc, w, h);
                oldBmp = SelectObject(memDc, bmp);
                bool ok = PrintWindow(hwnd, memDc, 2); // PW_RENDERFULLCONTENT
                if (!ok) return false;

                using (Bitmap img = Image.FromHbitmap(bmp))
                {
                    int[] probes = w > 760
                        ? new int[] { (int)(w * 0.72), (int)(w * 0.55) }
                        : new int[] { (int)(w * 0.50) };

                    for (int pi = 0; pi < probes.Length; pi++)
                    {
                        int xProbe = probes[pi];
                        // Sample chat background well above even a tall composer card with screenshots
                        int yBgStart = h >= (int)(520 * scale) ? Math.Max(40, h - (int)(450 * scale)) : Math.Max(0, h - (int)(260 * scale));
                        int yBgEnd = h >= (int)(520 * scale) ? Math.Max(yBgStart + 10, h - (int)(360 * scale)) : Math.Max(yBgStart + 10, h - (int)(185 * scale));
                        double[] bgs = new double[Math.Max(1, (yBgEnd - yBgStart) / 5 + 1)];
                        int bi = 0;
                        for (int y = yBgStart; y <= yBgEnd && bi < bgs.Length; y += 5)
                            bgs[bi++] = Lum(img.GetPixel(xProbe, y));
                        if (bi < 3) continue;
                        Array.Sort(bgs, 0, bi);
                        double bgLum = bgs[bi / 2];

                        int yScanTop = Math.Max(20, h - (int)(460 * scale));
                        int yScanBot = Math.Max(yScanTop + 10, h - (int)(12 * scale));
                        int yBot = -1;
                        for (int y = yScanBot; y >= yScanTop; y -= 2)
                        {
                            if (Math.Abs(Lum(img.GetPixel(xProbe, y)) - bgLum) >= 5.0)
                            {
                                yBot = y;
                                break;
                            }
                        }
                        if (yBot < 0) continue;

                        int yTop = yBot;
                        for (int y = yBot; y >= yScanTop; y--)
                        {
                            if (Math.Abs(Lum(img.GetPixel(xProbe, y)) - bgLum) >= 5.0)
                                yTop = y;
                            else if (yBot - y > (int)(40 * scale))
                                break;
                        }
                        int cardH = yBot - yTop;
                        if (cardH < (int)(42 * scale) || cardH > (int)(460 * scale)) continue;

                        int yMid = Math.Max(0, Math.Min(h - 1, yBot - (int)(28 * scale)));
                        int xl = xProbe;
                        int minX = (int)(w * 0.08);
                        while (xl > minX && Math.Abs(Lum(img.GetPixel(xl, yMid)) - bgLum) >= 5.0) xl -= 2;
                        int xr = xProbe;
                        int maxX = w - 8;
                        while (xr < maxX && Math.Abs(Lum(img.GetPixel(xr, yMid)) - bgLum) >= 5.0) xr += 2;
                        if (xr - xl < (int)(180 * scale)) continue;

                        // Target the text row above the bottom toolbar (safe even when attachments sit at top of card)
                        // Never auto-click the bottom-right corner button because Codex places Voice Chat there when empty!
                        int relY = Math.Max(yTop + (int)(14 * scale), yBot - (int)(62 * scale));
                        int relX = (xl + xr) / 2;
                        inputX = r.Left + relX;
                        inputY = r.Top + relY;
                        return true;
                    }
                }
            }
            catch { }
            finally
            {
                if (oldBmp != IntPtr.Zero && memDc != IntPtr.Zero) SelectObject(memDc, oldBmp);
                if (bmp != IntPtr.Zero) DeleteObject(bmp);
                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                if (winDc != IntPtr.Zero) ReleaseDC(hwnd, winDc);
            }
            return false;
        }

        private static double Lum(Color c)
        {
            return 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
        }

        public static IntPtr FindCodexDesktopWindow()
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr lp)
            {
                if (!IsWindowVisible(h)) return true;
                int len = GetWindowTextLength(h);
                if (len <= 0) return true;
                StringBuilder title = new StringBuilder(len + 1);
                GetWindowText(h, title, title.Capacity);
                if (title.ToString() != "ChatGPT") return true;
                StringBuilder cls = new StringBuilder(128);
                GetClassName(h, cls, cls.Capacity);
                if (cls.ToString() != "Chrome_WidgetWin_1") return true;
                try
                {
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (pid != 0)
                    {
                        using (Process proc = Process.GetProcessById((int)pid))
                        {
                            string pn = (proc.ProcessName ?? "").ToLowerInvariant();
                            if (pn == "chrome" || pn == "msedge" || pn == "brave" || pn == "opera" || pn == "vivaldi" || pn == "firefox")
                                return true;
                        }
                    }
                }
                catch { }
                RECT r;
                GetWindowRect(h, out r);
                if (IsIconic(h) || (r.Width > 300 && r.Height > 300))
                {
                    found = h;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        public static bool FocusWindow(IntPtr hwnd)
        {
            if (IsIconic(hwnd))
            {
                ShowWindow(hwnd, SW_RESTORE);
                Thread.Sleep(450);
            }
            if (GetForegroundWindow() == hwnd) return true;

            IntPtr fg = GetForegroundWindow();
            uint unused;
            uint fgTid = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out unused) : 0;
            uint curTid = GetCurrentThreadId();
            bool attached = false;
            if (fgTid != 0 && fgTid != curTid)
                attached = AttachThreadInput(fgTid, curTid, true);
            try
            {
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }
            finally
            {
                if (attached) AttachThreadInput(fgTid, curTid, false);
            }
            Thread.Sleep(350);
            if (GetForegroundWindow() != hwnd)
            {
                INPUT[] altTap = new INPUT[2];
                altTap[0].type = INPUT_KEYBOARD;
                altTap[0].u.ki.wVk = VK_MENU;
                altTap[1].type = INPUT_KEYBOARD;
                altTap[1].u.ki.wVk = VK_MENU;
                altTap[1].u.ki.dwFlags = KEYEVENTF_KEYUP;
                SendInput(2, altTap, Marshal.SizeOf(typeof(INPUT)));
                Thread.Sleep(100);
                SetForegroundWindow(hwnd);
                Thread.Sleep(350);
            }
            return GetForegroundWindow() == hwnd;
        }

        public static void ClickScreen(int x, int y)
        {
            SetCursorPos(x, y);
            Thread.Sleep(120);
            INPUT[] inp = new INPUT[2];
            inp[0].type = INPUT_MOUSE;
            inp[0].u.mi.dwFlags = MOUSEEVENTF_LEFTDOWN;
            inp[1].type = INPUT_MOUSE;
            inp[1].u.mi.dwFlags = MOUSEEVENTF_LEFTUP;
            SendInput(2, inp, Marshal.SizeOf(typeof(INPUT)));
        }

        public static string GetClipboardText()
        {
            if (!OpenClipboard(IntPtr.Zero)) return null;
            try
            {
                IntPtr h = GetClipboardData(CF_UNICODETEXT);
                if (h == IntPtr.Zero) return null;
                IntPtr ptr = GlobalLock(h);
                if (ptr == IntPtr.Zero) return null;
                try { return Marshal.PtrToStringUni(ptr); }
                finally { GlobalUnlock(h); }
            }
            catch { return null; }
            finally { CloseClipboard(); }
        }

        public static bool SetClipboardText(string text)
        {
            byte[] bytes = Encoding.Unicode.GetBytes((text ?? "") + "\0");
            for (int i = 0; i < 6; i++)
            {
                if (OpenClipboard(IntPtr.Zero))
                {
                    try
                    {
                        EmptyClipboard();
                        IntPtr hMem = GlobalAlloc(GMEM_MOVEABLE, new UIntPtr((uint)bytes.Length));
                        if (hMem == IntPtr.Zero) return false;
                        IntPtr ptr = GlobalLock(hMem);
                        if (ptr == IntPtr.Zero) return false;
                        Marshal.Copy(bytes, 0, ptr, bytes.Length);
                        GlobalUnlock(hMem);
                        return SetClipboardData(CF_UNICODETEXT, hMem) != IntPtr.Zero;
                    }
                    finally
                    {
                        CloseClipboard();
                    }
                }
                Thread.Sleep(50);
            }
            return false;
        }

        public static bool SendEnterOnly(IntPtr hwnd)
        {
            if (GetForegroundWindow() != hwnd) return false;
            INPUT[] ret = new INPUT[2];
            ret[0].type = INPUT_KEYBOARD; ret[0].u.ki.wVk = VK_RETURN;
            ret[1].type = INPUT_KEYBOARD; ret[1].u.ki.wVk = VK_RETURN; ret[1].u.ki.dwFlags = KEYEVENTF_KEYUP;
            SendInput(2, ret, Marshal.SizeOf(typeof(INPUT)));
            return true;
        }

        public static bool SendPasteAndEnter(string text, IntPtr hwnd)
        {
            string oldClip = GetClipboardText();
            bool clipOk = SetClipboardText(text);
            if (clipOk)
            {
                Thread.Sleep(110);
                if (GetForegroundWindow() != hwnd)
                {
                    if (oldClip != null) SetClipboardText(oldClip);
                    return false;
                }
                INPUT[] paste = new INPUT[4];
                paste[0].type = INPUT_KEYBOARD; paste[0].u.ki.wVk = VK_CONTROL;
                paste[1].type = INPUT_KEYBOARD; paste[1].u.ki.wVk = VK_V;
                paste[2].type = INPUT_KEYBOARD; paste[2].u.ki.wVk = VK_V; paste[2].u.ki.dwFlags = KEYEVENTF_KEYUP;
                paste[3].type = INPUT_KEYBOARD; paste[3].u.ki.wVk = VK_CONTROL; paste[3].u.ki.dwFlags = KEYEVENTF_KEYUP;
                SendInput(4, paste, Marshal.SizeOf(typeof(INPUT)));
            }
            else
            {
                INPUT[] uni = new INPUT[text.Length * 2];
                for (int i = 0; i < text.Length; i++)
                {
                    uni[i * 2].type = INPUT_KEYBOARD;
                    uni[i * 2].u.ki.wScan = text[i];
                    uni[i * 2].u.ki.dwFlags = KEYEVENTF_UNICODE;
                    uni[i * 2 + 1].type = INPUT_KEYBOARD;
                    uni[i * 2 + 1].u.ki.wScan = text[i];
                    uni[i * 2 + 1].u.ki.dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP;
                }
                SendInput((uint)uni.Length, uni, Marshal.SizeOf(typeof(INPUT)));
            }

            Thread.Sleep(320);
            if (GetForegroundWindow() != hwnd)
            {
                if (oldClip != null) SetClipboardText(oldClip);
                return false;
            }
            INPUT[] ret = new INPUT[2];
            ret[0].type = INPUT_KEYBOARD; ret[0].u.ki.wVk = VK_RETURN;
            ret[1].type = INPUT_KEYBOARD; ret[1].u.ki.wVk = VK_RETURN; ret[1].u.ki.dwFlags = KEYEVENTF_KEYUP;
            SendInput(2, ret, Marshal.SizeOf(typeof(INPUT)));

            if (oldClip != null)
            {
                string saved = oldClip;
                ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(750); SetClipboardText(saved); });
            }
            return true;
        }

        // --- Autostart (HKCU Run + respects Windows Settings -> Startup toggle) ---
        public static bool IsAutostartEnabled()
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(RunKeyPath))
                {
                    if (rk == null || rk.GetValue(AppRunName) == null) return false;
                }
                using (RegistryKey ap = Registry.CurrentUser.OpenSubKey(StartupApprovedPath))
                {
                    if (ap != null)
                    {
                        byte[] raw = ap.GetValue(AppRunName) as byte[];
                        if (raw != null && raw.Length >= 1 && (raw[0] == 3 || raw[0] == 1))
                            return false;
                    }
                }
                return true;
            }
            catch { return false; }
        }

        public static bool SetAutostart(bool enable)
        {
            string exe = Process.GetCurrentProcess().MainModule.FileName;
            return SetAutostartForExe(exe, enable);
        }

        public static bool SetAutostartForExe(string exePath, bool enable)
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (rk == null) return false;
                    if (enable && !string.IsNullOrEmpty(exePath))
                        rk.SetValue(AppRunName, "\"" + exePath + "\" --startup");
                    else
                        rk.DeleteValue(AppRunName, false);
                }
                if (enable)
                {
                    using (RegistryKey ap = Registry.CurrentUser.CreateSubKey(StartupApprovedPath))
                    {
                        if (ap != null)
                        {
                            byte[] enabledBytes = new byte[12];
                            enabledBytes[0] = 2;
                            ap.SetValue(AppRunName, enabledBytes, RegistryValueKind.Binary);
                        }
                    }
                }
                return true;
            }
            catch { return false; }
        }

        public static void RemoveStartupRegistryEntries()
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (rk != null) rk.DeleteValue(AppRunName, false);
                }
            }
            catch { }
            try
            {
                using (RegistryKey ap = Registry.CurrentUser.OpenSubKey(StartupApprovedPath, true))
                {
                    if (ap != null) ap.DeleteValue(AppRunName, false);
                }
            }
            catch { }
        }
    }

    public static class UpdateChecker
    {
        public const string RepoUrl = "https://github.com/MagInIimo/CodexTray";
        public const string LatestReleasePageUrl = "https://github.com/MagInIimo/CodexTray/releases/latest";
        public const string LatestExeDownloadUrl = "https://github.com/MagInIimo/CodexTray/releases/latest/download/CodexTray.exe";

        public static string GetCurrentVersionString()
        {
            try
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                if (v != null) return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build);
            }
            catch { }
            return "1.0.0";
        }

        public static bool TryCheckLatest(out string latestTag, out string releaseUrl)
        {
            latestTag = null;
            releaseUrl = LatestReleasePageUrl;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(LatestReleasePageUrl);
                req.Method = "HEAD";
                req.AllowAutoRedirect = false;
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;
                req.UserAgent = "CodexTray/" + GetCurrentVersionString();

                string location = null;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    if ((int)resp.StatusCode >= 300 && (int)resp.StatusCode < 400)
                        location = resp.Headers["Location"];
                }
                if (string.IsNullOrEmpty(location)) return false;
                int idx = location.LastIndexOf("/tag/", StringComparison.OrdinalIgnoreCase);
                if (idx < 0) return false;
                string tag = location.Substring(idx + 5).Trim().TrimEnd('/');
                string cleaned = (tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag.Substring(1) : tag).Trim();
                if (cleaned.IndexOf('-') >= 0) return false;

                Version remoteVer;
                if (!Version.TryParse(cleaned, out remoteVer)) return false;
                Version curVer = Assembly.GetExecutingAssembly().GetName().Version;
                if (curVer == null) return false;
                Version nr = new Version(remoteVer.Major, remoteVer.Minor, Math.Max(0, remoteVer.Build), Math.Max(0, remoteVer.Revision));
                Version nc = new Version(curVer.Major, curVer.Minor, Math.Max(0, curVer.Build), Math.Max(0, curVer.Revision));
                if (nr > nc)
                {
                    latestTag = tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag : ("v" + cleaned);
                    releaseUrl = LatestReleasePageUrl;
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static string DownloadAndVerifyLatestExe(Action<int> onProgress, bool requireNewer, out string error)
        {
            error = null;
            string tmpPath = Path.Combine(Path.GetTempPath(), "CodexTray_update_" + Guid.NewGuid().ToString("N") + ".exe");
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(LatestExeDownloadUrl);
                req.Method = "GET";
                req.AllowAutoRedirect = true;
                req.Timeout = 15000;
                req.ReadWriteTimeout = 20000;
                req.UserAgent = "CodexTray/" + GetCurrentVersionString();

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream src = resp.GetResponseStream())
                using (FileStream dst = File.Create(tmpPath))
                {
                    long total = resp.ContentLength;
                    byte[] buf = new byte[16384];
                    long readTotal = 0;
                    int lastPct = -1;
                    int n;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        dst.Write(buf, 0, n);
                        readTotal += n;
                        if (readTotal > 25 * 1024 * 1024)
                            throw new InvalidOperationException("Unexpectedly large update file");
                        if (onProgress != null && total > 0)
                        {
                            int pct = (int)Math.Max(0, Math.Min(100, (readTotal * 100) / total));
                            if (pct != lastPct) { lastPct = pct; onProgress(pct); }
                        }
                    }
                }

                FileInfo fi = new FileInfo(tmpPath);
                if (!fi.Exists || fi.Length < 100 * 1024)
                    throw new InvalidOperationException("Downloaded file is too small");

                byte[] mz = new byte[2];
                using (FileStream fs = File.OpenRead(tmpPath))
                {
                    if (fs.Read(mz, 0, 2) != 2 || mz[0] != 0x4D || mz[1] != 0x5A)
                        throw new InvalidOperationException("Downloaded file is not a valid Windows executable");
                }

                FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(tmpPath);
                if (!string.Equals(fvi.ProductName, "CodexTray", StringComparison.Ordinal))
                    throw new InvalidOperationException("Unexpected executable metadata");

                if (requireNewer)
                {
                    Version curVer = Assembly.GetExecutingAssembly().GetName().Version;
                    Version newVer = new Version(fvi.FileMajorPart, fvi.FileMinorPart, fvi.FileBuildPart, fvi.FilePrivatePart);
                    Version curNorm = new Version(curVer.Major, curVer.Minor, Math.Max(0, curVer.Build), Math.Max(0, curVer.Revision));
                    if (newVer <= curNorm)
                        throw new InvalidOperationException("Downloaded version is not newer");
                }

                if (onProgress != null) onProgress(100);
                return tmpPath;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                error = ex.Message;
                return null;
            }
        }

        public static bool LaunchSelfReplace(string downloadedExePath, out string error)
        {
            error = null;
            try
            {
                string currentExe = Process.GetCurrentProcess().MainModule.FileName;
                if (string.IsNullOrEmpty(currentExe) || !File.Exists(downloadedExePath))
                {
                    error = "Missing executable path";
                    return false;
                }
                string batPath = Path.Combine(Path.GetTempPath(), "CodexTray_upd_" + Guid.NewGuid().ToString("N") + ".cmd");
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("@echo off");
                sb.AppendLine("chcp 65001 >nul");
                sb.AppendLine("for /l %%i in (1,1,24) do (");
                sb.AppendLine("  move /y \"" + downloadedExePath + "\" \"" + currentExe + "\" >nul 2>&1 && goto run");
                sb.AppendLine("  ping -n 1 -w 250 127.0.0.1 >nul");
                sb.AppendLine(")");
                sb.AppendLine(":run");
                sb.AppendLine("if exist \"" + currentExe + "\" start \"\" \"" + currentExe + "\"");
                sb.AppendLine("if exist \"" + downloadedExePath + "\" del /f /q \"" + downloadedExePath + "\" >nul 2>&1");
                sb.AppendLine("del /f /q \"%~f0\" >nul 2>&1");

                File.WriteAllText(batPath, sb.ToString(), new UTF8Encoding(false));
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"" + batPath + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }

    public static class IconGenerator
    {
        public static void Generate(string outPath)
        {
            int[] sizes = new int[] { 16, 32, 48, 256 };
            byte[][] pngs = new byte[sizes.Length][];
            for (int i = 0; i < sizes.Length; i++)
            {
                using (Bitmap bmp = RenderIcon(sizes[i]))
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    pngs[i] = ms.ToArray();
                }
            }

            string dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            using (FileStream fs = File.Create(outPath))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                bw.Write((ushort)0);
                bw.Write((ushort)1);
                bw.Write((ushort)sizes.Length);
                int offset = 6 + sizes.Length * 16;
                for (int i = 0; i < sizes.Length; i++)
                {
                    int sz = sizes[i];
                    bw.Write((byte)(sz >= 256 ? 0 : sz));
                    bw.Write((byte)(sz >= 256 ? 0 : sz));
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)32);
                    bw.Write((uint)pngs[i].Length);
                    bw.Write((uint)offset);
                    offset += pngs[i].Length;
                }
                for (int i = 0; i < sizes.Length; i++)
                    bw.Write(pngs[i]);
            }
        }

        private static Bitmap RenderIcon(int sz)
        {
            Bitmap bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float pad = sz * 0.05f;
                float d = sz - pad * 2;
                float r = sz * 0.27f;

                using (GraphicsPath path = RoundedRect(pad, pad, d, d, r))
                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new PointF(0, 0), new PointF(sz, sz),
                    Color.FromArgb(0x7C, 0x3A, 0xED),
                    Color.FromArgb(0x38, 0xBD, 0xF8)))
                {
                    g.FillPath(bg, path);
                }

                float sw = Math.Max(1.5f, sz * 0.095f);
                using (Pen p = new Pen(Color.White, sw))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;
                    g.DrawLines(p, new PointF[] {
                        new PointF(sz * 0.28f, sz * 0.34f),
                        new PointF(sz * 0.48f, sz * 0.50f),
                        new PointF(sz * 0.28f, sz * 0.66f)
                    });
                    g.DrawLine(p, sz * 0.54f, sz * 0.66f, sz * 0.74f, sz * 0.66f);
                }
            }
            return bmp;
        }

        private static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
        {
            GraphicsPath gp = new GraphicsPath();
            float d = r * 2;
            gp.AddArc(x, y, d, d, 180, 90);
            gp.AddArc(x + w - d, y, d, d, 270, 90);
            gp.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            gp.AddArc(x, y + h - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }
    }
}
