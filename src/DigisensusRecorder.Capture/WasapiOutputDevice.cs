using System.Runtime.InteropServices;
using DigisensusRecorder.Audio;
using Windows.Win32;
using Windows.Win32.Media.Audio;
using Windows.Win32.System.Com;

namespace DigisensusRecorder.Capture;

public sealed class WasapiOutputDevice : IAudioDevice
{
    private const long BufferDuration = 2_000_000;

    private AudioThreadPriority? priority;
    private IMMDeviceEnumerator? enumerator;
    private IAudioClient? client;
    private IAudioRenderClient? renderClient;
    private PcmFormat format;
    private uint bufferFrames;
    private string? deviceId;

    public int Capacity => (int)bufferFrames;

    public void ThreadStarted() => priority = AudioThreadPriority.ForCurrentThread();

    public void ThreadEnding()
    {
        if (enumerator is not null) Marshal.ReleaseComObject(enumerator);
        enumerator = null;
        priority?.Dispose();
        priority = null;
    }

    public unsafe void Open()
    {
        Close();
        enumerator ??= (IMMDeviceEnumerator)new MMDeviceEnumerator();
        enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out var device);
        try
        {
            var clientInterface = typeof(IAudioClient).GUID;
            device.Activate(&clientInterface, CLSCTX.CLSCTX_ALL, null, out var activated);
            client = (IAudioClient)activated;
            var flags = PInvoke.AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | PInvoke.AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
            format = WaveFormats.InitializeWithFirstSupported(
                client, flags, BufferDuration, WaveFormats.Float(AudioOutput.Channels), WaveFormats.Integer(AudioOutput.Channels));
            client.GetBufferSize(out bufferFrames);

            var renderInterface = typeof(IAudioRenderClient).GUID;
            client.GetService(&renderInterface, out var service);
            try
            {
                renderClient = (IAudioRenderClient)Marshal.GetObjectForIUnknown((nint)service);
            }
            finally
            {
                Marshal.Release((nint)service);
            }
            deviceId = Microphones.Id(device);
        }
        catch
        {
            Close();
            throw;
        }
        finally
        {
            Marshal.ReleaseComObject(device);
        }
    }

    public void Close()
    {
        if (client is not null)
        {
            try
            {
                client.Stop();
            }
            catch (Exception error) when (error is COMException or InvalidCastException)
            {
            }
        }
        if (renderClient is not null) Marshal.ReleaseComObject(renderClient);
        if (client is not null) Marshal.ReleaseComObject(client);
        renderClient = null;
        client = null;
        deviceId = null;
    }

    public bool DefaultHasChanged()
    {
        if (enumerator is null) return false;
        try
        {
            enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out var device);
            try
            {
                return Microphones.Id(device) != deviceId;
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        catch (COMException)
        {
            return false;
        }
    }

    public int QueuedFrames()
    {
        client!.GetCurrentPadding(out var padding);
        return (int)padding;
    }

    public unsafe void Write(ReadOnlySpan<float> stereo)
    {
        var frames = (uint)(stereo.Length / AudioOutput.Channels);
        if (frames == 0) return;
        byte* data;
        renderClient!.GetBuffer(frames, &data);
        if (format.IsFloat)
        {
            stereo.CopyTo(new Span<float>(data, stereo.Length));
        }
        else
        {
            var integers = new Span<short>(data, stereo.Length);
            for (var index = 0; index < stereo.Length; index++)
            {
                integers[index] = (short)(Math.Clamp(stereo[index], -1f, 1f) * 32_767);
            }
        }
        renderClient.ReleaseBuffer(frames, 0);
    }

    public void Start() => client!.Start();

    public void Stop() => client!.Stop();

    public void Reset() => client!.Reset();
}
