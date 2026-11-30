using System.Buffers.Binary;

namespace DigisensusRecorder.Audio;

internal sealed class OggPageWriter
{
    private const int MaxSegments = 255;
    private const int PageFillBytes = 4096;
    private const int HeaderBytes = 27;
    private const byte BeginningOfStream = 0x02;
    private const byte EndOfStream = 0x04;

    private readonly Stream output;
    private readonly uint serial;
    private readonly byte[] lacing = new byte[MaxSegments];
    private readonly MemoryStream body = new();
    private int segments;
    private long granule;
    private byte flags;
    private uint sequence;

    public OggPageWriter(Stream output, uint serial)
    {
        this.output = output;
        this.serial = serial;
    }

    public void Add(ReadOnlySpan<byte> packet, long granule, bool first, bool last)
    {
        var needed = packet.Length / 255 + 1;
        if (needed > MaxSegments) throw OggOpusException.Ogg("add a packet");
        if (segments + needed > MaxSegments) WritePage();

        for (var full = 0; full < packet.Length / 255; full++) lacing[segments++] = 255;
        lacing[segments++] = (byte)(packet.Length % 255);
        body.Write(packet);
        this.granule = granule;
        if (first) flags |= BeginningOfStream;
        if (last) flags |= EndOfStream;
    }

    public void WritePendingPages(bool force)
    {
        if (segments == 0) return;
        if (force || body.Length >= PageFillBytes || segments >= MaxSegments) WritePage();
    }

    private void WritePage()
    {
        if (segments == 0) return;
        var header = new byte[HeaderBytes + segments];
        "OggS"u8.CopyTo(header);
        header[4] = 0;
        header[5] = flags;
        BinaryPrimitives.WriteInt64LittleEndian(header.AsSpan(6), granule);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(14), serial);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(18), sequence);
        header[26] = (byte)segments;
        lacing.AsSpan(0, segments).CopyTo(header.AsSpan(HeaderBytes));

        var payload = body.GetBuffer().AsSpan(0, (int)body.Length);
        var crc = OggCrc.Update(OggCrc.Update(0, header), payload);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(22), crc);

        output.Write(header);
        output.Write(payload);

        sequence++;
        segments = 0;
        flags = 0;
        body.SetLength(0);
    }
}
