using System.Runtime.InteropServices;
using DigisensusRecorder.Audio;
using Windows.Win32;
using Windows.Win32.Media.Audio;

namespace DigisensusRecorder.Capture;

internal static class WaveFormats
{
    private const int UnsupportedFormat = unchecked((int)0x88890008);

    public static PcmFormat Float(int channels) => new(StereoWriter.SampleRate, channels, 32, true);

    public static PcmFormat Integer(int channels) => new(StereoWriter.SampleRate, channels, 16, false);

    public static unsafe PcmFormat InitializeWithMixFormat(IAudioClient client, uint streamFlags, long bufferDuration)
    {
        WAVEFORMATEX* mix;
        client.GetMixFormat(&mix);
        try
        {
            var format = Describe(mix);
            if (!MonoConverter.CanConvert(format)) throw new COMException("The device's audio format isn't supported.", UnsupportedFormat);
            client.Initialize(AUDCLNT_SHAREMODE.AUDCLNT_SHAREMODE_SHARED, streamFlags, bufferDuration, 0, mix, null);
            return format;
        }
        finally
        {
            PInvoke.CoTaskMemFree(mix);
        }
    }

    public static unsafe int MixChannels(IAudioClient client)
    {
        WAVEFORMATEX* mix;
        client.GetMixFormat(&mix);
        var channels = Math.Max(1, (int)mix->nChannels);
        PInvoke.CoTaskMemFree(mix);
        return channels;
    }

    private static unsafe PcmFormat Describe(WAVEFORMATEX* format)
    {
        const ushort extensible = 0xFFFE;
        const int subFormatOffset = 24;
        uint tag = format->wFormatTag;
        if (tag == extensible && format->cbSize >= 22) tag = *(ushort*)((byte*)format + subFormatOffset);
        return new PcmFormat((int)format->nSamplesPerSec, format->nChannels, format->wBitsPerSample, tag == PInvoke.WAVE_FORMAT_IEEE_FLOAT);
    }

    public static unsafe PcmFormat InitializeWithFirstSupported(
        IAudioClient client, uint streamFlags, long bufferDuration, params PcmFormat[] candidates)
    {
        Exception? lastFailure = null;
        foreach (var candidate in candidates)
        {
            var format = new WAVEFORMATEX
            {
                wFormatTag = (ushort)(candidate.IsFloat ? PInvoke.WAVE_FORMAT_IEEE_FLOAT : PInvoke.WAVE_FORMAT_PCM),
                nChannels = (ushort)candidate.Channels,
                nSamplesPerSec = (uint)candidate.SampleRate,
                wBitsPerSample = (ushort)candidate.BitsPerSample,
                nBlockAlign = (ushort)candidate.BytesPerFrame,
                nAvgBytesPerSec = (uint)(candidate.SampleRate * candidate.BytesPerFrame),
                cbSize = 0,
            };
            try
            {
                client.Initialize(AUDCLNT_SHAREMODE.AUDCLNT_SHAREMODE_SHARED, streamFlags, bufferDuration, 0, &format, null);
                return candidate;
            }
            catch (Exception error) when (error is COMException { HResult: UnsupportedFormat } or ArgumentException)
            {
                lastFailure = error;
            }
        }
        throw new COMException(lastFailure?.Message ?? "No audio format was offered.", lastFailure?.HResult ?? UnsupportedFormat);
    }
}
