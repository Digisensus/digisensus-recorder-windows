using System.Buffers.Binary;

namespace DigisensusRecorder.Audio;

internal readonly record struct OggPageAt(long Offset, int Bytes, long Granule, uint Serial, byte Flags, int Segments)
{
    public long End => Offset + Bytes;

    public bool IsContinued => (Flags & 0x01) != 0;

    public bool BeginsStream => (Flags & 0x02) != 0;
}

internal sealed class OggPageStream : IDisposable
{
    public const int LongestPage = HeaderBytes + 255 + 255 * 255;
    private const int HeaderBytes = 27;

    private readonly FileStream file;
    private readonly byte[] window = new byte[LongestPage * 2];
    private long windowStart;
    private int windowFilled;

    public OggPageStream(string path)
    {
        file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.RandomAccess);
        Length = file.Length;
    }

    public long Length { get; }

    public void Dispose() => file.Dispose();

    public OggPageAt? FindPage(long from, long limit)
    {
        var at = Math.Max(0, from);
        limit = Math.Min(limit, Length);
        while (at < limit)
        {
            Show(at);
            var visible = window.AsSpan((int)(at - windowStart), (int)(windowStart + windowFilled - at));
            var found = visible.IndexOf("OggS"u8);
            if (found < 0)
            {
                if (windowStart + windowFilled >= Length) return null;
                at = windowStart + windowFilled - 3;
                continue;
            }
            at += found;
            if (at >= limit) return null;
            Show(at);
            if (PageStartingAt(at) is { } page) return page;
            at += 1;
        }
        return null;
    }

    public ReadOnlySpan<byte> Lacing(OggPageAt page)
    {
        Show(page.Offset);
        return window.AsSpan((int)(page.Offset - windowStart) + HeaderBytes, page.Segments);
    }

    public ReadOnlySpan<byte> Body(OggPageAt page)
    {
        Show(page.Offset);
        var start = (int)(page.Offset - windowStart) + HeaderBytes + page.Segments;
        return window.AsSpan(start, page.Bytes - HeaderBytes - page.Segments);
    }

    private OggPageAt? PageStartingAt(long at)
    {
        var available = window.AsSpan((int)(at - windowStart), (int)(windowStart + windowFilled - at));
        if (available.Length < HeaderBytes || available[4] != 0) return null;
        int segments = available[26];
        if (available.Length < HeaderBytes + segments) return null;
        var bytes = HeaderBytes + segments;
        for (var index = 0; index < segments; index++) bytes += available[HeaderBytes + index];
        if (available.Length < bytes) return null;
        var page = available[..bytes];
        if (!HasValidChecksum(page)) return null;
        return new OggPageAt(
            at, bytes,
            BinaryPrimitives.ReadInt64LittleEndian(page[6..]),
            BinaryPrimitives.ReadUInt32LittleEndian(page[14..]),
            page[5], segments);
    }

    private void Show(long at)
    {
        var end = windowStart + windowFilled;
        if (at >= windowStart && at <= end && (at + LongestPage <= end || end >= Length)) return;
        file.Position = at;
        windowStart = at;
        windowFilled = 0;
        while (windowFilled < window.Length)
        {
            var read = file.Read(window, windowFilled, window.Length - windowFilled);
            if (read == 0) break;
            windowFilled += read;
        }
    }

    private static bool HasValidChecksum(ReadOnlySpan<byte> page)
    {
        var stored = BinaryPrimitives.ReadUInt32LittleEndian(page[22..]);
        var crc = OggCrc.Update(0, page[..22]);
        crc = OggCrc.Update(crc, stackalloc byte[4]);
        crc = OggCrc.Update(crc, page[26..]);
        return crc == stored;
    }
}
