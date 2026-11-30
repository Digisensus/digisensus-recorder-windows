using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace DigisensusRecorder.Audio;

public sealed class WavWriter : IDisposable
{
    private const int HeaderBytes = 44;
    private const int BytesPerSample = 2;

    private readonly FileStream file;
    private readonly int channels;
    private readonly int sampleRate;
    private long dataBytes;
    private bool finished;

    public WavWriter(string path, int sampleRate, int channels)
    {
        this.sampleRate = sampleRate;
        this.channels = channels;
        file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16);
        file.Write(Header(0));
    }

    public void Write(ReadOnlySpan<short> interleaved)
    {
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException();
        var bytes = MemoryMarshal.AsBytes(interleaved);
        file.Write(bytes);
        dataBytes += bytes.Length;
    }

    public void Flush() => file.Flush();

    public void Finish()
    {
        if (finished) return;
        finished = true;
        file.Position = 0;
        file.Write(Header(dataBytes));
        file.Dispose();
    }

    public void Dispose() => Finish();

    private byte[] Header(long bytes)
    {
        var size = (uint)Math.Min(bytes, uint.MaxValue - HeaderBytes);
        var header = new byte[HeaderBytes];
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), size + HeaderBytes - 8);
        "WAVEfmt "u8.CopyTo(header.AsSpan(8));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(22), (ushort)channels);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(24), (uint)sampleRate);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(28), (uint)(sampleRate * channels * BytesPerSample));
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(32), (ushort)(channels * BytesPerSample));
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(34), BytesPerSample * 8);
        "data"u8.CopyTo(header.AsSpan(36));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(40), size);
        return header;
    }
}

public sealed class WavReader : IDisposable
{
    private readonly FileStream file;
    private readonly int bytesPerSample;
    private readonly bool isFloat;
    private long remainingBytes;
    private byte[] scratch = [];

    public int SampleRate { get; }
    public int Channels { get; }
    public long Frames { get; }

    public WavReader(string path)
    {
        file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
        try
        {
            Span<byte> riff = stackalloc byte[12];
            file.ReadExactly(riff);
            if (!riff[..4].SequenceEqual("RIFF"u8) || !riff[8..].SequenceEqual("WAVE"u8))
            {
                throw new InvalidDataException("Not a WAV file.");
            }

            var format = 0;
            var bits = 0;
            Span<byte> chunk = stackalloc byte[8];
            while (true)
            {
                file.ReadExactly(chunk);
                var size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
                if (chunk[..4].SequenceEqual("fmt "u8))
                {
                    var body = new byte[size];
                    file.ReadExactly(body);
                    format = BinaryPrimitives.ReadUInt16LittleEndian(body);
                    Channels = BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(2));
                    SampleRate = (int)BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(4));
                    bits = BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(14));
                    if (format == 0xFFFE && body.Length >= 26) format = BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(24));
                    if (size % 2 == 1) file.Position += 1;
                }
                else if (chunk[..4].SequenceEqual("data"u8))
                {
                    var available = file.Length - file.Position;
                    remainingBytes = size == 0 || size > available ? available : size;
                    break;
                }
                else
                {
                    file.Position += size + size % 2;
                }
            }

            isFloat = format == 3;
            bytesPerSample = bits / 8;
            var supported = (format == 1 && bits == 16) || (format == 3 && bits == 32);
            if (!supported || Channels == 0) throw new InvalidDataException("Only 16-bit and float WAV files are supported.");
            Frames = remainingBytes / (bytesPerSample * Channels);
            remainingBytes = Frames * bytesPerSample * Channels;
        }
        catch (EndOfStreamException)
        {
            file.Dispose();
            throw new InvalidDataException("Not a WAV file.");
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    public int Read(Span<float> interleaved)
    {
        var wantedFrames = interleaved.Length / Channels;
        var wantedBytes = (int)Math.Min(remainingBytes, (long)wantedFrames * Channels * bytesPerSample);
        if (wantedBytes == 0) return 0;
        if (scratch.Length < wantedBytes) scratch = new byte[wantedBytes];
        var read = file.ReadAtLeast(scratch.AsSpan(0, wantedBytes), wantedBytes, throwOnEndOfStream: false);
        read -= read % (bytesPerSample * Channels);
        remainingBytes -= read;
        var bytes = scratch.AsSpan(0, read);
        if (isFloat)
        {
            MemoryMarshal.Cast<byte, float>(bytes).CopyTo(interleaved);
        }
        else
        {
            var samples = MemoryMarshal.Cast<byte, short>(bytes);
            for (var index = 0; index < samples.Length; index++) interleaved[index] = samples[index] / 32_768f;
        }
        return read / (bytesPerSample * Channels);
    }

    public void Dispose() => file.Dispose();
}
