using System.Runtime.InteropServices;
using DigisensusRecorder.Audio;
using Windows.Win32;
using Windows.Win32.Media.Audio;
using Windows.Win32.System.Com;
using Windows.Win32.System.Com.StructuredStorage;

namespace DigisensusRecorder.Capture;

public sealed record Microphone(string Id, string Name, bool IsDefault);

public sealed class NoMicrophoneException() : Exception("No microphone found.");

public static class Microphones
{
    private const long BufferDuration = 10_000_000;
    private const int NotFound = unchecked((int)0x80070490);

    public static IReadOnlyList<Microphone> All()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        var defaultId = DefaultDevice(enumerator) is { } device ? Id(device) : null;
        var microphones = new List<Microphone>();
        foreach (var endpoint in ActiveCaptureDevices(enumerator))
        {
            var id = Id(endpoint);
            microphones.Add(new Microphone(id, Name(endpoint), id == defaultId));
        }
        return microphones;
    }

    internal static IEnumerable<IMMDevice> ActiveCaptureDevices(IMMDeviceEnumerator enumerator)
    {
        enumerator.EnumAudioEndpoints(EDataFlow.eCapture, DEVICE_STATE.DEVICE_STATE_ACTIVE, out var devices);
        devices.GetCount(out var count);
        for (uint index = 0; index < count; index++)
        {
            devices.Item(index, out var device);
            yield return device;
        }
    }

    internal static unsafe WasapiCapture Open(string? deviceId)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        var device = deviceId is null ? null : DeviceWithId(enumerator, deviceId);
        device ??= DefaultDevice(enumerator) ?? throw new NoMicrophoneException();

        var clientInterface = typeof(IAudioClient).GUID;
        device.Activate(&clientInterface, CLSCTX.CLSCTX_ALL, null, out var activated);
        var client = (IAudioClient)activated;
        try
        {
            var channels = WaveFormats.MixChannels(client);

            var flags = PInvoke.AUDCLNT_STREAMFLAGS_EVENTCALLBACK | PInvoke.AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM
                | PInvoke.AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
            var format = WaveFormats.InitializeWithFirstSupported(
                client, flags, BufferDuration, WaveFormats.Float(channels), WaveFormats.Integer(channels));
            return new WasapiCapture(client, format, Downmix.First, $"microphone ({Name(device)})");
        }
        catch
        {
            Marshal.ReleaseComObject(client);
            throw;
        }
    }

    internal static unsafe string Id(IMMDevice device)
    {
        Windows.Win32.Foundation.PWSTR id;
        device.GetId(&id);
        try
        {
            return id.ToString();
        }
        finally
        {
            PInvoke.CoTaskMemFree(id.Value);
        }
    }

    internal static string Name(IMMDevice device)
    {
        try
        {
            device.OpenPropertyStore(STGM.STGM_READ, out var properties);
            properties.GetValue(PInvoke.PKEY_Device_FriendlyName, out var value);
            try
            {
                return value.pwszVal.ToString();
            }
            finally
            {
                PInvoke.PropVariantClear(ref value);
            }
        }
        catch (COMException)
        {
            return "";
        }
    }

    private static IMMDevice? DefaultDevice(IMMDeviceEnumerator enumerator)
    {
        foreach (var role in new[] { ERole.eCommunications, ERole.eConsole })
        {
            try
            {
                enumerator.GetDefaultAudioEndpoint(EDataFlow.eCapture, role, out var device);
                return device;
            }
            catch (COMException error) when (error.HResult == NotFound)
            {
            }
        }
        return null;
    }

    private static IMMDevice? DeviceWithId(IMMDeviceEnumerator enumerator, string id)
    {
        try
        {
            enumerator.GetDevice(id, out var device);
            return device;
        }
        catch (COMException)
        {
            return null;
        }
    }
}
