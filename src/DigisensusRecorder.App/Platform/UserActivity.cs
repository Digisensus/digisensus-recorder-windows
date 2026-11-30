using System.Runtime.InteropServices;

namespace DigisensusRecorder.App;

public static class UserActivity
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput
    {
        public uint Size;
        public uint Time;
    }

    public static TimeSpan Idle
    {
        get
        {
            var last = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
            if (!GetLastInputInfo(ref last)) return TimeSpan.Zero;
            return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - last.Time));
        }
    }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInput last);
}
