using System.Diagnostics;
using DigisensusRecorder.Core;
using Microsoft.VisualBasic.FileIO;

namespace DigisensusRecorder.App;

public sealed class WindowsShell : IFileTrash, ILinkOpener
{
    public void Trash(string path)
    {
        if (!File.Exists(path)) return;
        FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
    }

    private static readonly string[] OpenedSchemes = ["https", "http", "mailto", "ms-settings", "ms-windows-store"];

    public void Open(string link)
    {
        if (Uri.TryCreate(link, UriKind.Absolute, out var address) && OpenedSchemes.Contains(address.Scheme)) Start(link);
    }

    public void OpenFile(string path) => Start(path);

    public static void Reveal(string path)
    {
        if (File.Exists(path)) Process.Start("explorer.exe", $"/select,\"{path}\"");
        else Start(Path.GetDirectoryName(path) ?? path);
    }

    private static void Start(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or FileNotFoundException or InvalidOperationException)
        {
        }
    }
}
