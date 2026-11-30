using System.Runtime.InteropServices;

namespace DigisensusRecorder.App;

public sealed class OnlyCopy : IDisposable
{
    private const string Name = "DigisensusRecorder.OnlyCopy";
    private const string ShowName = "DigisensusRecorder.ShowWindow";
    private const uint AnyProcess = 0xFFFFFFFF;

    private readonly Mutex claimed;
    private readonly EventWaitHandle asked;
    private readonly RegisteredWaitHandle waiting;

    private OnlyCopy(Mutex claimed, Action show)
    {
        this.claimed = claimed;
        asked = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
        waiting = ThreadPool.RegisterWaitForSingleObject(asked, (_, _) => show(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public static OnlyCopy? Claim(Action show)
    {
        try
        {
            var claimed = new Mutex(initiallyOwned: true, Name, out var isFirst);
            if (isFirst) return new OnlyCopy(claimed, show);
            claimed.Dispose();
        }
        catch (UnauthorizedAccessException)
        {
        }
        return null;
    }

    public static void AskTheRunningCopyToShow()
    {
        try
        {
            if (!EventWaitHandle.TryOpenExisting(ShowName, out var other)) return;
            using (other)
            {
                AllowSetForegroundWindow(AnyProcess);
                other.Set();
            }
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException)
        {
        }
    }

    public void Dispose()
    {
        waiting.Unregister(null);
        asked.Dispose();
        try
        {
            claimed.ReleaseMutex();
        }
        catch (ApplicationException)
        {
        }
        claimed.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);
}
