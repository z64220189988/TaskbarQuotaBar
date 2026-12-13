using System.Runtime.InteropServices;
using System.Text;

namespace TaskbarQuotaBar;

// 偵測指定螢幕是否被全螢幕視窗（影片播放器、瀏覽器全螢幕、全螢幕遊戲）蓋滿；
// 支援雙螢幕（就算焦點切到另一顆螢幕，正在播全螢幕影片的那顆螢幕一樣會自動讓位）。
internal static class FullscreenDetector
{
    private const int DWMWA_CLOAKED = 14;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    private static readonly HashSet<string> IgnoredClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Shell_InputSwitchTopLevelWindow",
        "Windows.UI.Core.CoreWindow",
        "ImmersiveLauncher",
        "ForegroundStaging",
        "MultitaskingViewFrame",
        "Xaml_WindowedPopupClass",
        "EdgeUiInputTopWndClass",
        "NativeHWNDHost",
        "TaskListThumbnailWnd"
    };

    // taskbarHwnd: the taskbar on that screen. Windows are listed top to bottom, so reaching the taskbar first
    // means it is still drawn above everything covering the screen and nothing is really fullscreen.
    public static bool IsScreenFullscreen(Rectangle bounds, IntPtr taskbarHwnd, IntPtr selfHwnd, IntPtr otherSelfHwnd = default)
    {
        bool covered = false;
        var sb = new StringBuilder(128);

        EnumWindows((hWnd, _) =>
        {
            if (hWnd == selfHwnd || hWnd == otherSelfHwnd) return true;
            if (taskbarHwnd != IntPtr.Zero && hWnd == taskbarHwnd) return false;
            if (!IsWindowVisible(hWnd) || IsIconic(hWnd)) return true;

            // 跳過被 DWM 隱藏（其他虛擬桌面或休眠 UWP）的視窗
            if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                return true;

            long exStyle = GetWindowLongPtr(hWnd, GWL_EXSTYLE).ToInt64();
            if ((exStyle & WS_EX_TOOLWINDOW) != 0) return true;

            if (!GetWindowRect(hWnd, out var r)) return true;
            int w = r.Right - r.Left;
            int h = r.Bottom - r.Top;
            if (w <= 0 || h <= 0) return true;

            // 視窗必須覆蓋該螢幕完整寬高（包含工作列區域），容忍 2px 邊界誤差
            if (r.Left > bounds.Left + 2 || r.Top > bounds.Top + 2 ||
                r.Right < bounds.Right - 2 || r.Bottom < bounds.Bottom - 2)
                return true;

            sb.Clear();
            int len = GetClassName(hWnd, sb, sb.Capacity);
            if (len > 0 && IgnoredClasses.Contains(sb.ToString()))
                return true;

            covered = true;
            return false; // 已找到全螢幕視窗，提早結束列舉
        }, IntPtr.Zero);

        return covered;
    }
}
