using System.Globalization;

namespace DigisensusRecorder.Core;

internal sealed class UploadTooLargeException(long limit) : Exception
{
    public long Limit { get; } = limit;
}

internal static class UploadCopy
{
    private const int LowestBitrate = 24_000;

    public static string? ThatFits(long limit, string file, IRecordingAudio audio, IAppLog log, CancellationToken cancellation)
    {
        if (new FileInfo(file).Length <= limit) return null;
        if (audio.Duration(file) is not { } duration || duration <= 0) throw new UploadTooLargeException(limit);
        var bitrate = Math.Max(LowestBitrate, (int)(limit * 8 / duration * 0.9));
        while (true)
        {
            cancellation.ThrowIfCancellationRequested();
            var copy = audio.Copy(file, bitrate, cancellation);
            var size = new FileInfo(copy).Length;
            if (size <= limit)
            {
                log.Write(string.Create(CultureInfo.InvariantCulture,
                    $"uploading a {bitrate / 1000} kbps copy of {Path.GetFileName(file)}, {size} bytes"));
                return copy;
            }
            Delete(copy);
            if (bitrate == LowestBitrate) throw new UploadTooLargeException(limit);
            bitrate = Math.Max(LowestBitrate, (int)(bitrate * (double)limit / size * 0.9));
        }
    }

    public static void Delete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
