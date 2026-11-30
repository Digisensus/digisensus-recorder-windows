using System.Runtime.InteropServices;

namespace DigisensusRecorder.Capture;

internal sealed class AudioThreadPriority : IDisposable
{
    private readonly nint task;

    private AudioThreadPriority(nint task) => this.task = task;

    public static AudioThreadPriority ForCurrentThread()
    {
        try
        {
            uint index = 0;
            return new AudioThreadPriority(AvSetMmThreadCharacteristicsW("Audio", ref index));
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return new AudioThreadPriority(0);
        }
    }

    public void Dispose()
    {
        if (task != 0) AvRevertMmThreadCharacteristics(task);
    }

    [DllImport("avrt.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern nint AvSetMmThreadCharacteristicsW(string taskName, ref uint taskIndex);

    [DllImport("avrt.dll", ExactSpelling = true)]
    private static extern int AvRevertMmThreadCharacteristics(nint task);
}
