using System.Runtime.InteropServices;
using DigisensusRecorder.Audio;
using Windows.Win32;
using Windows.Win32.Media.Audio;
using Windows.Win32.System.Com;

namespace DigisensusRecorder.Capture;

public sealed class TonePlayer : IDisposable
{
    private const long BufferDuration = 2_000_000;
    private static readonly TimeSpan RefillInterval = TimeSpan.FromMilliseconds(10);

    private readonly IAudioClient client;
    private readonly IAudioRenderClient renderClient;
    private readonly PcmFormat format;
    private readonly uint bufferFrames;
    private readonly object queueLock = new();
    private Thread? thread;
    private volatile bool stopping;
    private float[] samples = [];
    private int position;
    private bool looping;

    public unsafe TonePlayer()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out var device);
        var clientInterface = typeof(IAudioClient).GUID;
        device.Activate(&clientInterface, CLSCTX.CLSCTX_ALL, null, out var activated);
        client = (IAudioClient)activated;

        var flags = PInvoke.AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | PInvoke.AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
        format = WaveFormats.InitializeWithFirstSupported(client, flags, BufferDuration, WaveFormats.Float(2), WaveFormats.Integer(2));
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
    }

    public void Start()
    {
        if (thread is not null) return;
        stopping = false;
        client.Start();
        thread = new Thread(Run) { IsBackground = true, Name = "tone player" };
        thread.Start();
    }

    public void Play(float[] mono, bool looping = false)
    {
        lock (queueLock)
        {
            samples = mono;
            position = 0;
            this.looping = looping;
        }
    }

    public void Stop()
    {
        if (thread is null) return;
        stopping = true;
        thread.Join();
        thread = null;
        try
        {
            client.Stop();
        }
        catch (COMException)
        {
        }
    }

    public void Dispose()
    {
        Stop();
        Marshal.ReleaseComObject(renderClient);
        Marshal.ReleaseComObject(client);
    }

    private void Run()
    {
        try
        {
            while (!stopping)
            {
                Refill();
                Thread.Sleep(RefillInterval);
            }
        }
        catch (COMException)
        {
        }
    }

    private unsafe void Refill()
    {
        client.GetCurrentPadding(out var padding);
        var frames = bufferFrames - padding;
        if (frames == 0) return;

        byte* data;
        renderClient.GetBuffer(frames, &data);
        var bytes = new Span<byte>(data, (int)frames * format.BytesPerFrame);
        bytes.Clear();
        lock (queueLock)
        {
            for (var frame = 0; frame < frames; frame++)
            {
                if (position >= samples.Length)
                {
                    if (!looping || samples.Length == 0) break;
                    position = 0;
                }
                Write(samples[position++], bytes[(frame * format.BytesPerFrame)..]);
            }
        }
        renderClient.ReleaseBuffer(frames, 0);
    }

    private void Write(float sample, Span<byte> frame)
    {
        if (format.IsFloat)
        {
            var channels = MemoryMarshal.Cast<byte, float>(frame[..format.BytesPerFrame]);
            channels.Fill(sample);
        }
        else
        {
            var channels = MemoryMarshal.Cast<byte, short>(frame[..format.BytesPerFrame]);
            channels.Fill((short)(Math.Clamp(sample, -1f, 1f) * 32_767));
        }
    }
}
