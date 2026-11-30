using System.Buffers.Binary;
using System.Text;
using Concentus;
using Concentus.Enums;

namespace DigisensusRecorder.Audio;

public sealed class OggOpusEncoder : IDisposable
{
    public const int SampleRate = 48_000;
    public const int FrameSize = 960;
    private const int MappingFamilyOfIndependentStreams = 255;

    private readonly int channels;
    private readonly IOpusMultiStreamEncoder encoder;
    private readonly FileStream file;
    private readonly OggPageWriter pages;
    private readonly int preSkip;
    private readonly int streams;
    private readonly int coupled;
    private readonly byte[] mapping;
    private readonly byte[] packetBuffer = new byte[1276 * 8];
    private float[] carry;
    private int carryCount;
    private long samplesIn;
    private long framesOut;
    private bool finished;

    public OggOpusEncoder(string path, int channels, int bitrate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(channels, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(channels, 8);
        this.channels = channels;
        carry = new float[FrameSize * channels * 4];
        mapping = new byte[channels];
        try
        {
            encoder = OpusCodecFactory.CreateMultiStreamEncoder(
                SampleRate, channels, MappingFamilyOfIndependentStreams, out streams, out coupled, mapping,
                OpusApplication.OPUS_APPLICATION_VOIP);
            encoder.Bitrate = bitrate;
            encoder.UseVBR = true;
            encoder.SignalType = OpusSignal.OPUS_SIGNAL_VOICE;
            encoder.Complexity = 10;
            encoder.MaxBandwidth = OpusBandwidth.OPUS_BANDWIDTH_WIDEBAND;
            preSkip = encoder.Lookahead;
        }
        catch (Exception error) when (error is not OggOpusException)
        {
            throw OggOpusException.Opus("create an encoder", error);
        }

        file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16);
        pages = new OggPageWriter(file, (uint)Random.Shared.Next(1, int.MaxValue));
        pages.Add(Header(), 0, first: true, last: false);
        pages.WritePendingPages(force: true);
        pages.Add(Tags(), 0, first: false, last: false);
        pages.WritePendingPages(force: true);
    }

    public void Append(ReadOnlySpan<float> interleaved)
    {
        ObjectDisposedException.ThrowIf(finished, this);
        AppendToCarry(interleaved);
        samplesIn += interleaved.Length / channels;
        EncodeCarry(last: false);
    }

    public void Finish()
    {
        if (finished) return;
        var wanted = samplesIn + preSkip;
        var padding = (wanted + FrameSize - 1) / FrameSize * FrameSize - framesOut * FrameSize - carryCount / channels;
        if (padding < 0) padding = 0;
        AppendSilenceToCarry((int)padding * channels);
        EncodeCarry(last: true);
        pages.WritePendingPages(force: true);
        file.Dispose();
        encoder.Dispose();
        finished = true;
    }

    public void Dispose()
    {
        if (finished) return;
        finished = true;
        file.Dispose();
        encoder.Dispose();
    }

    private void EncodeCarry(bool last)
    {
        var frameSamples = FrameSize * channels;
        var finalGranule = samplesIn + preSkip;
        var offset = 0;
        while (carryCount - offset >= frameSamples)
        {
            var isLast = last && carryCount - offset - frameSamples < frameSamples;
            int bytes;
            try
            {
                bytes = encoder.EncodeMultistream(carry.AsSpan(offset, frameSamples), FrameSize, packetBuffer, packetBuffer.Length);
            }
            catch (Exception error)
            {
                throw OggOpusException.Opus("encode a frame", error);
            }
            if (bytes <= 0) throw OggOpusException.Opus("encode a frame", new InvalidDataException($"{bytes} bytes"));
            framesOut += 1;
            var granule = isLast ? Math.Min(framesOut * FrameSize, finalGranule) : framesOut * FrameSize;
            pages.Add(packetBuffer.AsSpan(0, bytes), granule, first: false, last: isLast);
            pages.WritePendingPages(force: false);
            offset += frameSamples;
        }
        carry.AsSpan(offset, carryCount - offset).CopyTo(carry);
        carryCount -= offset;
    }

    private void AppendToCarry(ReadOnlySpan<float> samples)
    {
        ReserveCarry(samples.Length);
        samples.CopyTo(carry.AsSpan(carryCount));
        carryCount += samples.Length;
    }

    private void AppendSilenceToCarry(int count)
    {
        ReserveCarry(count);
        carry.AsSpan(carryCount, count).Clear();
        carryCount += count;
    }

    private void ReserveCarry(int extra)
    {
        if (carryCount + extra <= carry.Length) return;
        Array.Resize(ref carry, Math.Max(carry.Length * 2, carryCount + extra));
    }

    private byte[] Header()
    {
        var data = new byte[21 + channels];
        "OpusHead"u8.CopyTo(data);
        data[8] = 1;
        data[9] = (byte)channels;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(10), (ushort)preSkip);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), SampleRate);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(16), 0);
        data[18] = MappingFamilyOfIndependentStreams;
        data[19] = (byte)streams;
        data[20] = (byte)coupled;
        mapping.CopyTo(data.AsSpan(21));
        return data;
    }

    private byte[] Tags()
    {
        var vendor = Encoding.UTF8.GetBytes(encoder.GetVersionString());
        var data = new byte[8 + 4 + vendor.Length + 4];
        "OpusTags"u8.CopyTo(data);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), (uint)vendor.Length);
        vendor.CopyTo(data.AsSpan(12));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12 + vendor.Length), 0);
        return data;
    }
}
