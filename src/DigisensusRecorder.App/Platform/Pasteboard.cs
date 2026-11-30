using System.Runtime.InteropServices;
using System.Windows;

namespace DigisensusRecorder.App;

public static class Pasteboard
{
    public static bool Copy(string text)
    {
        if (text.Length == 0) return false;
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }
}
