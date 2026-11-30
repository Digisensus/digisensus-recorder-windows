using System.Runtime.InteropServices;
using DigisensusRecorder.Audio;
using Windows.Win32;
using Windows.Win32.Media.Audio;

namespace DigisensusRecorder.Capture;

internal static class ProcessLoopback
{
    private const long BufferDuration = 10_000_000;
    private const ushort BlobVariant = 65;
    private static readonly TimeSpan ActivationTimeout = TimeSpan.FromSeconds(5);

    [StructLayout(LayoutKind.Sequential)]
    private struct BlobPropertyVariant
    {
        public ushort Type;
        public ushort Reserved1;
        public ushort Reserved2;
        public ushort Reserved3;
        public uint Size;
        public nint Data;
    }

    [DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = true)]
    private static extern int ActivateAudioInterfaceAsync(
        [MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath,
        in Guid interfaceId,
        nint activationParams,
        IActivateAudioInterfaceCompletionHandler completionHandler,
        out IActivateAudioInterfaceAsyncOperation activationOperation);

    [ComImport]
    [Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAgileObject
    {
    }

    private sealed class CompletionHandler : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly ManualResetEventSlim Completed = new(false);

        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation activateOperation) => Completed.Set();
    }

    public static WasapiCapture Open(uint processId, bool includeProcessTree, string name)
    {
        var client = Activate(processId, includeProcessTree);
        try
        {
            var flags = PInvoke.AUDCLNT_STREAMFLAGS_LOOPBACK | PInvoke.AUDCLNT_STREAMFLAGS_EVENTCALLBACK
                | PInvoke.AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | PInvoke.AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
            var format = WaveFormats.InitializeWithFirstSupported(
                client, flags, BufferDuration, WaveFormats.Float(2), WaveFormats.Integer(2));
            return new WasapiCapture(client, format, Downmix.Average, name);
        }
        catch
        {
            Marshal.ReleaseComObject(client);
            throw;
        }
    }

    private static unsafe IAudioClient Activate(uint processId, bool includeProcessTree)
    {
        var activation = new AUDIOCLIENT_ACTIVATION_PARAMS
        {
            ActivationType = AUDIOCLIENT_ACTIVATION_TYPE.AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK,
        };
        activation.ProcessLoopbackParams.TargetProcessId = processId;
        activation.ProcessLoopbackParams.ProcessLoopbackMode = includeProcessTree
            ? PROCESS_LOOPBACK_MODE.PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE
            : PROCESS_LOOPBACK_MODE.PROCESS_LOOPBACK_MODE_EXCLUDE_TARGET_PROCESS_TREE;

        var variant = new BlobPropertyVariant
        {
            Type = BlobVariant,
            Size = (uint)sizeof(AUDIOCLIENT_ACTIVATION_PARAMS),
            Data = (nint)(&activation),
        };

        var handler = new CompletionHandler();
        var started = ActivateAudioInterfaceAsync(
            PInvoke.VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK, typeof(IAudioClient).GUID, (nint)(&variant), handler, out var operation);
        Marshal.ThrowExceptionForHR(started);
        if (!handler.Completed.Wait(ActivationTimeout))
        {
            throw new TimeoutException("Windows didn't answer the request to capture an app's audio.");
        }

        Windows.Win32.Foundation.HRESULT result;
        operation.GetActivateResult(&result, out var activated);
        Marshal.ThrowExceptionForHR(result.Value);
        GC.KeepAlive(handler);
        return (IAudioClient)activated;
    }
}
