using System.Runtime.InteropServices;
using DigisensusRecorder.Audio;
using Windows.Win32;
using Windows.Win32.Media.Audio;
using Windows.Win32.System.Com;

namespace DigisensusRecorder.Capture;

internal static class EndpointLoopback
{
    private const long BufferDuration = 10_000_000;

    public static unsafe WasapiCapture Open()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out var device);
        var name = $"everything played on {Microphones.Name(device)}";
        try
        {
            return Open(device, name, convert: true);
        }
        catch (Exception error) when (AudioFailure.Is(error))
        {
            return Open(device, name, convert: false);
        }
    }

    private static unsafe WasapiCapture Open(IMMDevice device, string name, bool convert)
    {
        var clientInterface = typeof(IAudioClient).GUID;
        device.Activate(&clientInterface, CLSCTX.CLSCTX_ALL, null, out var activated);
        var client = (IAudioClient)activated;
        try
        {
            var flags = PInvoke.AUDCLNT_STREAMFLAGS_LOOPBACK | PInvoke.AUDCLNT_STREAMFLAGS_EVENTCALLBACK;
            PcmFormat format;
            if (convert)
            {
                flags |= PInvoke.AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | PInvoke.AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
                var channels = WaveFormats.MixChannels(client);
                format = WaveFormats.InitializeWithFirstSupported(
                    client, flags, BufferDuration, WaveFormats.Float(channels), WaveFormats.Integer(channels));
            }
            else
            {
                format = WaveFormats.InitializeWithMixFormat(client, flags, BufferDuration);
            }
            return new WasapiCapture(client, format, Downmix.Average, name);
        }
        catch
        {
            Marshal.ReleaseComObject(client);
            throw;
        }
    }
}
