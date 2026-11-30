using Concentus;

namespace DigisensusRecorder.Audio;

public sealed record OggOpusInfo(int Channels, int PreSkip, byte Family, int Streams, int Coupled, IReadOnlyList<byte> Mapping);

public delegate void OggOpusSink(ReadOnlySpan<float> interleaved, int frames);

public static class OggOpusDecoder
{
    private const int SampleRate = 48_000;
    private const int LongestFrame = 5760;

    public static OggOpusInfo Decode(string path, OggOpusSink sink)
    {
        OggOpusInfo? info = null;
        IOpusDecoder? single = null;
        IOpusMultiStreamDecoder? multistream = null;
        var pcm = Array.Empty<float>();
        long decoded = 0;

        try
        {
            OggPageReader.Read(path, (page, packets) =>
            {
                for (var index = 0; index < packets.Count; index++)
                {
                    var packet = packets[index];
                    if (info is null)
                    {
                        info = ParseHeader(packet);
                        try
                        {
                            if (info.Family == 0)
                            {
                                single = OpusCodecFactory.CreateDecoder(SampleRate, info.Channels);
                            }
                            else
                            {
                                multistream = OpusCodecFactory.CreateMultiStreamDecoder(
                                    SampleRate, info.Channels, info.Streams, info.Coupled, info.Mapping.ToArray());
                            }
                        }
                        catch (Exception error)
                        {
                            throw OggOpusException.Opus("create a decoder", error);
                        }
                        pcm = new float[LongestFrame * info.Channels];
                        continue;
                    }
                    if (packet.AsSpan().StartsWith("OpusTags"u8)) continue;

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

                    var start = 0;
                    var count = frames;
                    if (decoded < info.PreSkip)
                    {
                        start = (int)Math.Min(count, info.PreSkip - decoded);
                        count -= start;
                    }
                    if (index == packets.Count - 1 && page.Granule >= 0)
                    {
                        var allowed = page.Granule - decoded - start;
                        if (allowed < count) count = (int)Math.Max(0, allowed);
                    }
                    decoded += frames;
                    if (count > 0) sink(pcm.AsSpan(start * info.Channels, count * info.Channels), count);
                }
            });
        }
        finally
        {
            single?.Dispose();
            multistream?.Dispose();
        }
        return info ?? throw OggOpusException.NotOggOpus();
    }

    public static double? Duration(string path)
    {
        int? preSkip = null;
        long last = -1;
        try
        {
            OggPageReader.Read(path, (page, packets) =>
            {
                if (preSkip is null && packets.Count > 0) preSkip = ParseHeader(packets[0]).PreSkip;
                if (page.Granule > last) last = page.Granule;
            });
        }
        catch (Exception error) when (error is OggOpusException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
        if (preSkip is null || last < 0) return null;
        return Math.Max(0, last - preSkip.Value) / (double)SampleRate;
    }

    internal static OggOpusInfo ParseHeader(byte[] packet)
    {
        if (packet.Length < 19 || !packet.AsSpan().StartsWith("OpusHead"u8)) throw OggOpusException.NotOggOpus();
        int channels = packet[9];
        var preSkip = packet[10] | packet[11] << 8;
        var family = packet[18];
        if (channels == 0) throw OggOpusException.Unsupported("no channels");
        if (family == 0)
        {
            if (channels > 2) throw OggOpusException.Unsupported($"{channels} channels in family 0");
            return new OggOpusInfo(channels, preSkip, 0, 1, channels - 1, channels == 1 ? [0] : [0, 1]);
        }
        if (packet.Length < 21 + channels) throw OggOpusException.Unsupported("truncated header");
        return new OggOpusInfo(channels, preSkip, family, packet[19], packet[20], packet[21..(21 + channels)]);
    }
}
