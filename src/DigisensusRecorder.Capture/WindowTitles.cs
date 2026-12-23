using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace DigisensusRecorder.Capture;

internal static class WindowTitles
{
    public static IReadOnlyList<string> OfProcesses(IReadOnlySet<uint> processIds, bool withPopUps = false)
    {
        var titles = new List<string>();
        PInvoke.EnumWindows((window, _) =>
        {
            PInvoke.GetWindowThreadProcessId(window, out var processId);
            if (!processIds.Contains(processId) || !PInvoke.IsWindowVisible(window)) return true;
            if (!withPopUps && IsPopUp(window)) return true;
            var length = PInvoke.GetWindowTextLength(window);
            if (length <= 0) return true;
            Span<char> text = new char[length + 1];
            var copied = PInvoke.GetWindowText(window, text);
            if (copied > 0) titles.Add(new string(text[..copied]));
            return true;
        }, default(LPARAM));
        return titles;
    }

    private static bool IsPopUp(HWND window) => !PInvoke.GetWindow(window, GET_WINDOW_CMD.GW_OWNER).IsNull;
}
