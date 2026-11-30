using Concentus;

namespace DigisensusRecorder.Audio;

public sealed class OggOpusStream : IDisposable
{
    public const int SampleRate = 48_000;
    private const int LongestFrame = 5760;
    private const int PreRoll = 3840;
    private const int NarrowEnough = 16_384;

    private readonly OggPageStream pages;
    private readonly OggOpusInfo info;
    private readonly IOpusDecoder? single;
    private readonly IOpusMultiStreamDecoder? multistream;
    private readonly uint serial;
    private readonly long firstAudioPage;
    private readonly long endGranule;
    private readonly float[] pcm;
    private byte[] partial = new byte[4096];
    private int partialBytes;
    private bool skippingContinuation;
    private OggPageAt? page;
    private int segment;
    private int bodyOffset;
    private long nextPage;
    private long decoded;
    private long wantedFrom;
    private int pendingStart;
    private int pendingCount;

    public OggOpusStream(string path)
    {
        pages = new OggPageStream(path);
        try
        {
            if (pages.FindPage(0, pages.Length) is not { BeginsStream: true } head) throw OggOpusException.NotOggOpus();
            serial = head.Serial;
            page = head;
            nextPage = head.End;
            if (!NextPacket(out var header, out _)) throw OggOpusException.NotOggOpus();
            info = OggOpusDecoder.ParseHeader(header.ToArray());
            firstAudioPage = FirstAudioPage();
            endGranule = LastGranule();
            try
            {
                if (info.Family == 0) single = OpusCodecFactory.CreateDecoder(SampleRate, info.Channels);
                else multistream = OpusCodecFactory.CreateMultiStreamDecoder(SampleRate, info.Channels, info.Streams, info.Coupled, info.Mapping.ToArray());
            }
            catch (Exception error)
            {
                throw OggOpusException.Opus("create a decoder", error);
            }
            pcm = new float[LongestFrame * info.Channels];
            Seek(0);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public int Channels => info.Channels;

    public long Length => Math.Max(0, endGranule - info.PreSkip);

    public double Duration => Length / (double)SampleRate;

    public long Position { get; private set; }

    public void Dispose()
    {
        single?.Dispose();
        multistream?.Dispose();
        pages.Dispose();
    }

    public void Seek(long frame)
    {
        frame = Math.Clamp(frame, 0, Length);
        var target = frame + info.PreSkip;
        partialBytes = 0;
        skippingContinuation = false;
        pendingCount = 0;
        if (PageEndingBy(target - PreRoll) is { } before)
        {
            StartAfter(before);
        }
        else
        {
            page = null;
            nextPage = firstAudioPage;
            decoded = 0;
        }
        single?.ResetState();
        multistream?.ResetState();
        wantedFrom = target;
        Position = frame;
    }

    public int Read(Span<float> interleaved)
    {
        var channels = info.Channels;
        var wanted = interleaved.Length / channels;
        var written = 0;
        while (written < wanted)
        {
            if (pendingCount == 0)
            {
                if (!DecodeNextPacket()) break;
                continue;
            }
            var count = Math.Min(pendingCount, wanted - written);
            pcm.AsSpan(pendingStart * channels, count * channels).CopyTo(interleaved[(written * channels)..]);
            pendingStart += count;
            pendingCount -= count;
            written += count;
        }
        Position += written;
        return written;
    }

    private bool DecodeNextPacket()
    {
        if (!NextPacket(out var packet, out var granuleAfter)) return false;
        if (decoded == 0 && packet.StartsWith("OpusTags"u8)) return true;

        int frames;
        try
        {
            frames = multistream is not null
                ? multistream.DecodeMultistream(packet, pcm, LongestFrame, false)
                : single!.Decode(packet, pcm, LongestFrame, false);
        }
        catch (Exception error)
        {
            throw OggOpusException.Opus("decode a frame", error);
        }
        if (frames < 0) throw OggOpusException.Opus("decode a frame", new InvalidDataException($"{frames}"));

        var from = Math.Max(decoded, wantedFrom);
        var to = Math.Min(decoded + frames, endGranule);
        if (granuleAfter >= 0) to = Math.Min(to, granuleAfter);
        if (to > from)
        {
            pendingStart = (int)(from - decoded);
            pendingCount = (int)(to - from);
        }
        decoded = granuleAfter >= 0 ? granuleAfter : decoded + frames;
        return true;
    }

    private bool NextPacket(out ReadOnlySpan<byte> packet, out long granuleAfter)
    {
        packet = default;
        granuleAfter = -1;
        while (true)
        {
            if (page is not { } current || segment >= current.Segments)
            {
                if (!ShowNextPage()) return false;
                continue;
            }
            var lacing = pages.Lacing(current);
            var start = bodyOffset;
            var complete = false;
            while (segment < lacing.Length)
            {
                int length = lacing[segment++];
                bodyOffset += length;
                if (length < 255)
                {
                    complete = true;
                    break;
                }
            }
            var piece = pages.Body(current)[start..bodyOffset];
            if (skippingContinuation)
            {
                if (complete) skippingContinuation = false;
                continue;
            }
            if (!complete)
            {
                KeepPartial(piece);
                continue;
            }
            if (partialBytes > 0)
            {
                KeepPartial(piece);
                packet = partial.AsSpan(0, partialBytes);
                partialBytes = 0;
            }
            else
            {
                packet = piece;
            }
            if (lacing[segment..].IndexOfAnyExcept((byte)255) < 0) granuleAfter = current.Granule;
            return true;
        }
    }

    private bool ShowNextPage()
    {
        while (pages.FindPage(nextPage, pages.Length) is { } found)
        {
            nextPage = found.End;
            if (found.Serial != serial) continue;
            if (found.IsContinued && partialBytes == 0) skippingContinuation = true;
            if (!found.IsContinued)
            {
                partialBytes = 0;
                skippingContinuation = false;
            }
            page = found;
            segment = 0;
            bodyOffset = 0;
            return true;
        }
        return false;
    }

    private void StartAfter(OggPageAt before)
    {
        var lacing = pages.Lacing(before);
        var completed = lacing.LastIndexOfAnyExcept((byte)255) + 1;
        var completedBytes = 0;
        for (var index = 0; index < completed; index++) completedBytes += lacing[index];
        KeepPartial(pages.Body(before)[completedBytes..]);
        page = before;
        segment = before.Segments;
        nextPage = before.End;
        decoded = before.Granule;
    }

    private void KeepPartial(ReadOnlySpan<byte> piece)
    {
        if (partial.Length < partialBytes + piece.Length) Array.Resize(ref partial, Math.Max(partial.Length * 2, partialBytes + piece.Length));
        piece.CopyTo(partial.AsSpan(partialBytes));
        partialBytes += piece.Length;
    }

    private long FirstAudioPage()
    {
        var afterHead = nextPage;
        if (!NextPacket(out var second, out _)) return afterHead;
        var isTags = second.StartsWith("OpusTags"u8);
        var tagsEnd = nextPage;
        partialBytes = 0;
        skippingContinuation = false;
        return isTags ? tagsEnd : afterHead;
    }

    private long LastGranule()
    {
        foreach (var tail in new long[] { 8_192, OggPageStream.LongestPage * 2, pages.Length })
        {
            long last = -1;
            var at = Math.Max(firstAudioPage, pages.Length - tail);
            while (pages.FindPage(at, pages.Length) is { } found)
            {
                at = found.End;
                if (found.Serial == serial && found.Granule > last) last = found.Granule;
            }
            if (last >= 0) return last;
            if (pages.Length - tail <= firstAudioPage) break;
        }
        return 0;
    }

    private OggPageAt? PageEndingBy(long granule)
    {
        if (granule <= 0) return null;
        OggPageAt? best = null;
        var low = firstAudioPage;
        var high = pages.Length;
        while (high - low > NarrowEnough)
        {
            var middle = low + (high - low) / 2;
            if (DatedPage(middle, high) is { } found && found.Granule <= granule)
            {
                best = found;
                low = found.End;
            }
            else
            {
                high = middle;
            }
        }
        while (DatedPage(low, high) is { } found && found.Granule <= granule)
        {
            best = found;
            low = found.End;
        }
        return best;
    }

    private OggPageAt? DatedPage(long from, long limit)
    {
        while (pages.FindPage(from, limit) is { } found)
        {
            if (found.Serial == serial && found.Granule >= 0) return found;
            from = found.End;
        }
        return null;
    }
}
