using System.Runtime.InteropServices;
using Windows.Win32.Media.Audio;
using Windows.Win32.System.Com;

namespace DigisensusRecorder.Capture;

public sealed record MicrophoneSession(uint ProcessId, string Device, bool IsActive, bool IsSystemSounds);

public static class MicrophoneUse
{
    public static IReadOnlyList<MicrophoneSession> Sessions()
    {
        var sessions = new List<MicrophoneSession>();
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        foreach (var device in Microphones.ActiveCaptureDevices(enumerator))
        {
            try
            {
                sessions.AddRange(SessionsOn(device));
            }
            catch (COMException)
            {
            }
        }
        return sessions;
    }

    public static IReadOnlySet<uint> ProcessesRecording()
    {
        var own = (uint)Environment.ProcessId;
        return Sessions()
            .Where(session => session.IsActive && !session.IsSystemSounds && session.ProcessId != 0 && session.ProcessId != own)
            .Select(session => session.ProcessId)
            .ToHashSet();
    }

    private static unsafe List<MicrophoneSession> SessionsOn(IMMDevice device)
    {
        var sessions = new List<MicrophoneSession>();
        var name = Microphones.Name(device);
        var managerInterface = typeof(IAudioSessionManager2).GUID;
        device.Activate(&managerInterface, CLSCTX.CLSCTX_ALL, null, out var activated);
        var manager = (IAudioSessionManager2)activated;
        var enumerator = manager.GetSessionEnumerator();
        enumerator.GetCount(out var count);
        for (var index = 0; index < count; index++)
        {
            enumerator.GetSession(index, out var control);
            if (control is not IAudioSessionControl2 session) continue;
            AudioSessionState state;
            session.GetState(&state);
            session.GetProcessId(out var processId);
            var isSystemSounds = session.IsSystemSoundsSession().Value == 0;
            sessions.Add(new MicrophoneSession(processId, name, state == AudioSessionState.AudioSessionStateActive, isSystemSounds));
        }
        return sessions;
    }
}
