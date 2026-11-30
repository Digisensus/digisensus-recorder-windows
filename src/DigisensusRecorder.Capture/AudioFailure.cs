using System.Runtime.InteropServices;

namespace DigisensusRecorder.Capture;

public static class AudioFailure
{
    public static bool Is(Exception error) =>
        error is COMException or ArgumentException or UnauthorizedAccessException or InvalidCastException or NotImplementedException
            or NotSupportedException or TimeoutException or EntryPointNotFoundException or NoMicrophoneException;
}
