using System.Runtime.InteropServices;
using DigisensusRecorder.Audio;
using Windows.Win32.Foundation;
using Windows.Win32.Media.Audio;

namespace DigisensusRecorder.Capture;

public delegate void MonoSamples(ReadOnlySpan<float> mono, TimeSpan time);

internal sealed class WasapiCapture : IDisposable
{
    private const uint Silent = (uint)_AUDCLNT_BUFFERFLAGS.AUDCLNT_BUFFERFLAGS_SILENT;
    private const uint Discontinuity = (uint)_AUDCLNT_BUFFERFLAGS.AUDCLNT_BUFFERFLAGS_DATA_DISCONTINUITY;
    private const uint TimestampError = (uint)_AUDCLNT_BUFFERFLAGS.AUDCLNT_BUFFERFLAGS_TIMESTAMP_ERROR;

    private readonly IAudioClient client;
    private readonly PcmFormat format;
    private readonly Downmix downmix;
    private readonly string name;
    private readonly AutoResetEvent ready = new(false);
    private readonly object statisticsLock = new();
    private IAudioCaptureClient? captureClient;
    private Thread? thread;
    private volatile bool stopping;
    private readonly LinearResampler? resampler;
    private float[] mono = new float[4_800];
    private float[] resampled = [];

    private long packets;
    private long frames;
    private long silentPackets;
    private long discontinuities;
    private long packetsWithoutDeviceTime;
    private TimeSpan? firstTime;
    private TimeSpan? lastTime;
    private float peak;
    private TimeSpan longestGap;
    private TimeSpan longestGapAt;

    public WasapiCapture(IAudioClient client, PcmFormat format, Downmix downmix, string name)
    {
        this.client = client;
        this.format = format;
        this.downmix = downmix;
        this.name = name;
        if (format.SampleRate != StereoWriter.SampleRate) resampler = new LinearResampler(format.SampleRate, StereoWriter.SampleRate);
    }

    public CaptureStatistics Statistics
    {
        get
        {
            lock (statisticsLock)
            {
                var description = $"{format.SampleRate} Hz, {format.Channels} ch, {format.BitsPerSample}-bit {(format.IsFloat ? "float" : "integer")}";
                return new CaptureStatistics(name, description, format.SampleRate, packets, frames, silentPackets, discontinuities,
                    packetsWithoutDeviceTime, firstTime, lastTime, peak, longestGap, longestGapAt);
            }
        }
    }

    public unsafe void Start(MonoSamples onSamples, Action<Exception> onFailure)
    {
        var captureInterface = typeof(IAudioCaptureClient).GUID;
        client.GetService(&captureInterface, out var service);
        try
        {
            captureClient = (IAudioCaptureClient)Marshal.GetObjectForIUnknown((nint)service);
        }
        finally
        {
            Marshal.Release((nint)service);
        }
        client.SetEventHandle(new HANDLE(ready.SafeWaitHandle.DangerousGetHandle()));
        client.Start();

        thread = new Thread(() => Run(onSamples, onFailure)) { IsBackground = true, Name = $"capture {name}" };
        thread.Start();
    }

    public void Stop()
    {
        if (thread is null) return;
        stopping = true;
        ready.Set();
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
        if (captureClient is not null) Marshal.ReleaseComObject(captureClient);
        Marshal.ReleaseComObject(client);
        ready.Dispose();
    }

    private void Run(MonoSamples onSamples, Action<Exception> onFailure)
    {
        try
        {
            using var priority = AudioThreadPriority.ForCurrentThread();
            while (!stopping)
            {
                ready.WaitOne(200);
                while (!stopping && ReadPacket(onSamples))
                {
                }
            }
        }
        catch (Exception error) when (AudioFailure.Is(error) || error is IOException)
        {
            if (!stopping) onFailure(error);
        }
    }

    private unsafe bool ReadPacket(MonoSamples onSamples)
    {
        captureClient!.GetNextPacketSize(out var waiting);
        if (waiting == 0) return false;

        byte* data;
        ulong deviceTime = 0;
        captureClient.GetBuffer(&data, out var count, out var flags, null, &deviceTime);
        var frameCount = (int)count;
        if (mono.Length < frameCount) mono = new float[frameCount];
        var samples = mono.AsSpan(0, frameCount);
        var silent = (flags & Silent) != 0 || data is null;
        if (silent)
        {
            samples.Clear();
        }
        else
        {
            MonoConverter.Convert(new ReadOnlySpan<byte>(data, frameCount * format.BytesPerFrame), format, downmix, samples);
        }
        captureClient.ReleaseBuffer(count);
        if (frameCount == 0) return true;

        var hasDeviceTime = deviceTime != 0 && (flags & TimestampError) == 0;
        var time = hasDeviceTime
            ? TimeSpan.FromTicks((long)deviceTime)
            : AudioTime.Now - AudioTime.Of(frameCount, format.SampleRate);

        float packetPeak = 0;
        foreach (var sample in samples) packetPeak = MathF.Max(packetPeak, MathF.Abs(sample));
        lock (statisticsLock)
        {
            packets++;
            frames += frameCount;
            if (silent) silentPackets++;
            if ((flags & Discontinuity) != 0) discontinuities++;
            if (!hasDeviceTime) packetsWithoutDeviceTime++;
            firstTime ??= time;
            if (lastTime is { } previousEnd && time - previousEnd > longestGap)
            {
                longestGap = time - previousEnd;
                longestGapAt = time - firstTime.Value;
            }
            lastTime = time + AudioTime.Of(frameCount, format.SampleRate);
            peak = MathF.Max(peak, packetPeak);
        }

        if (resampler is null)
        {
            onSamples(samples, time);
            return true;
        }
        var longest = resampler.LongestOutput(frameCount);
        if (resampled.Length < longest) resampled = new float[longest];
        var produced = resampler.Process(samples, resampled);
        if (produced > 0) onSamples(resampled.AsSpan(0, produced), time);
        return true;
    }
}
