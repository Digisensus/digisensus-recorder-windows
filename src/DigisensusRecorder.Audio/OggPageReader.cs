using System.Buffers.Binary;

namespace DigisensusRecorder.Audio;

internal readonly record struct OggPage(long Granule, uint Serial, bool BeginsStream, bool EndsStream);

internal static class OggPageReader
{
    private const int HeaderBytes = 27;
    private const int ChunkBytes = 1 << 16;

    public static void Read(string path, Action<OggPage, IReadOnlyList<byte[]>> onPage)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, ChunkBytes);
        var buffer = new byte[ChunkBytes * 2];
        var filled = 0;
        var position = 0;
        var sawPage = false;
        uint? serial = null;
        var partial = new MemoryStream();
        var skippingContinuation = false;

        while (true)
        {
            if (position > 0)
            {
                Buffer.BlockCopy(buffer, position, buffer, 0, filled - position);
                filled -= position;
                position = 0;
            }
            if (filled == buffer.Length) Array.Resize(ref buffer, buffer.Length * 2);
            var read = file.Read(buffer, filled, buffer.Length - filled);
            var atEnd = read == 0;
            filled += read;

            while (true)
            {
                var start = buffer.AsSpan(position, filled - position).IndexOf("OggS"u8);
                if (start < 0)
                {
                    position = Math.Max(position, filled - 3);
                    break;
                }
                position += start;
                var available = filled - position;
                if (available < HeaderBytes) break;
                int segments = buffer[position + 26];
                if (available < HeaderBytes + segments) break;
                var bodyBytes = 0;
                for (var index = 0; index < segments; index++) bodyBytes += buffer[position + HeaderBytes + index];
                var pageBytes = HeaderBytes + segments + bodyBytes;
                if (available < pageBytes)
                {
                    if (atEnd) position = filled;
                    break;
                }

                var page = buffer.AsSpan(position, pageBytes);
                if (!HasValidChecksum(page))
                {
                    position += 1;
                    continue;
                }
                position += pageBytes;
                sawPage = true;

                var flags = page[5];
                var header = new OggPage(
                    BinaryPrimitives.ReadInt64LittleEndian(page[6..]),
                    BinaryPrimitives.ReadUInt32LittleEndian(page[14..]),
                    (flags & 0x02) != 0,
                    (flags & 0x04) != 0);
                if (serial is null)
                {
                    if (!header.BeginsStream) throw OggOpusException.NotOggOpus();
                    serial = header.Serial;
                }
                if (header.Serial != serial) continue;

                var continued = (flags & 0x01) != 0;
                if (continued && partial.Length == 0) skippingContinuation = true;
                if (!continued && partial.Length > 0) partial.SetLength(0);

                var packets = new List<byte[]>();
                var offset = HeaderBytes + segments;
                for (var index = 0; index < segments; index++)
                {
                    int length = page[HeaderBytes + index];
                    if (!skippingContinuation) partial.Write(page.Slice(offset, length));
                    offset += length;
                    if (length == 255) continue;
                    if (skippingContinuation)
                    {
                        skippingContinuation = false;
                        continue;
                    }
                    packets.Add(partial.ToArray());
                    partial.SetLength(0);
                }
                onPage(header, packets);
            }

            if (atEnd) break;
        }
        if (!sawPage) throw OggOpusException.NotOggOpus();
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
