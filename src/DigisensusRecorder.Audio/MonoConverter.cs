using System.Runtime.InteropServices;

namespace DigisensusRecorder.Audio;

public enum Downmix
{
    Average,
    First,
}

public readonly record struct PcmFormat(int SampleRate, int Channels, int BitsPerSample, bool IsFloat)
{
    public int BytesPerFrame => Channels * BitsPerSample / 8;
}

public static class MonoConverter
{
    public static bool CanConvert(PcmFormat format) =>
        format.Channels > 0 && format.SampleRate > 0
        && ((format.IsFloat && format.BitsPerSample == 32) || (!format.IsFloat && format.BitsPerSample is 16 or 32));

    public static void Convert(ReadOnlySpan<byte> interleaved, PcmFormat format, Downmix downmix, Span<float> mono)
    {
        var channels = format.Channels;
        var used = downmix == Downmix.First ? 1 : channels;
        var frames = mono.Length;
        mono.Clear();

        if (format.IsFloat)
        {
            var samples = MemoryMarshal.Cast<byte, float>(interleaved);
            for (var channel = 0; channel < used; channel++)
            {
                for (var frame = 0; frame < frames; frame++) mono[frame] += samples[frame * channels + channel];
            }
        }
        else if (format.BitsPerSample == 16)
        {
            var samples = MemoryMarshal.Cast<byte, short>(interleaved);
            for (var channel = 0; channel < used; channel++)
            {
                for (var frame = 0; frame < frames; frame++) mono[frame] += samples[frame * channels + channel] / 32_768f;
            }
        }
        else
        {
            var samples = MemoryMarshal.Cast<byte, int>(interleaved);
            for (var channel = 0; channel < used; channel++)
            {
                for (var frame = 0; frame < frames; frame++) mono[frame] += samples[frame * channels + channel] / 2_147_483_648f;
            }
        }

        if (used > 1)
        {
            var scale = 1f / used;
            for (var frame = 0; frame < frames; frame++) mono[frame] *= scale;
        }
    }
}
