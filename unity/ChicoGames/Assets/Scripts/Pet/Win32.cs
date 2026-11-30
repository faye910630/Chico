using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Chico.Pet
{
    /// <summary>桌寵需要的 Windows API：透明置頂視窗、滑鼠、原生右鍵選單。</summary>
    public static class Win32
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MARGINS { public int Left, Right, Top, Bottom; }

        public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
        public const uint WS_POPUP = 0x80000000, WS_VISIBLE = 0x10000000;
        public const uint WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20, SWP_SHOWWINDOW = 0x40;
        public const int VK_LBUTTON = 0x01, VK_RBUTTON = 0x02;
        public const uint SPI_GETWORKAREA = 0x30;
        public const uint MF_STRING = 0x0, MF_SEPARATOR = 0x800, MF_POPUP = 0x10, MF_CHECKED = 0x8, MF_GRAYED = 0x1;
        public const uint TPM_RETURNCMD = 0x100, TPM_RIGHTBUTTON = 0x2;
        public const uint WM_NULL = 0x0;

        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern uint GetDoubleClickTime();
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool SystemParametersInfo(uint action, uint param, ref RECT rect, uint winIni);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hwnd, out RECT r);
        [DllImport("dwmapi.dll")] public static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
        public const uint LWA_ALPHA = 0x2;
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);

        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentProcessId();

        [DllImport("user32.dll")] public static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string text);
        [DllImport("user32.dll")] public static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);
        [DllImport("user32.dll")] public static extern bool DestroyMenu(IntPtr menu);

        public static bool KeyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

        /// <summary>找這個程式的 Unity 主視窗。</summary>
        public static IntPtr FindMainWindow()
        {
            uint me = GetCurrentProcessId();
            IntPtr found = IntPtr.Zero;
            EnumWindows((h, _) =>
            {
                GetWindowThreadProcessId(h, out uint pid);
                if (pid != me) return true;
                var sb = new StringBuilder(64);
                GetClassName(h, sb, sb.Capacity);
                if (sb.ToString() == "UnityWndClass")
                {
                    found = h;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        // ---------------------------------------------------------- 多螢幕
        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);

        /// <summary>某一點所在螢幕的工作區（不含工作列）；點在螢幕外時取最近的螢幕。</summary>
        public static RECT WorkAreaAt(int x, int y, out IntPtr monitor)
        {
            monitor = MonitorFromPoint(new POINT { X = x, Y = y }, 2);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref mi)) return mi.rcWork;
            return PrimaryWorkArea();
        }

        // ---------------------------------------------------------- 視窗列舉（爬視窗用）
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT r, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int v, int size);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int cmd);
        public const int SW_HIDE = 0, SW_SHOWNOACTIVATE = 4, SW_RESTORE = 9;
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

        /// <summary>看得到的視窗外框（不含陰影）；最小化、隱藏、被系統藏起來的回傳 null。</summary>
        public static RECT? WinRect(IntPtr hwnd)
        {
            if (!IsWindow(hwnd) || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return null;
            if (DwmGetWindowAttribute(hwnd, 14, out int cloaked, 4) == 0 && cloaked != 0) return null;
            if (DwmGetWindowAttribute(hwnd, 9, out RECT r, Marshal.SizeOf(typeof(RECT))) != 0) GetWindowRect(hwnd, out r);
            return r;
        }

        /// <summary>視窗頂端中間是不是真的看得到（沒有被別的視窗蓋住）。</summary>
        static bool TopVisible(IntPtr hwnd, RECT r)
        {
            var h = WindowFromPoint(new POINT { X = (r.Left + r.Right) / 2, Y = r.Top + 4 });
            return h != IntPtr.Zero && GetAncestor(h, 2) == hwnd;
        }

        /// <summary>可以爬的視窗：有標題、不是自己、不是工具視窗、夠大、頂端看得到。</summary>
        public static System.Collections.Generic.List<(IntPtr, RECT)> ListWindows()
        {
            var res = new System.Collections.Generic.List<(IntPtr, RECT)>();
            uint me = GetCurrentProcessId();
            EnumWindows((h, _) =>
            {
                if (GetWindowTextLength(h) == 0) return true;
                GetWindowThreadProcessId(h, out uint pid);
                if (pid == me) return true;
                if (((long)GetWindowLongPtr(h, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return true;
                var r = WinRect(h);
                if (r.HasValue && r.Value.Right - r.Value.Left > 60 && r.Value.Bottom - r.Value.Top > 60 && TopVisible(h, r.Value))
                    res.Add((h, r.Value));
                return true;
            }, IntPtr.Zero);
            return res;
        }

        /// <summary>主螢幕的工作區（不含工作列）。</summary>
        public static RECT PrimaryWorkArea()
        {
            var r = new RECT();
            if (!SystemParametersInfo(SPI_GETWORKAREA, 0, ref r, 0))
                r = new RECT { Left = 0, Top = 0, Right = GetSystemMetrics(0), Bottom = GetSystemMetrics(1) };
            return r;
        }
    }
}
