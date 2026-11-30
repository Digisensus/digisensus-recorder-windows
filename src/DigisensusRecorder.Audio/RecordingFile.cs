namespace DigisensusRecorder.Audio;

public static class RecordingFile
{
    public const string FileExtension = "ogg";
    public const string CaptureSuffix = ".capture.wav";
    public const int OpusBitrate = 24_000;
    public const int MonoOpusBitrate = OpusBitrate / 2;

    private static readonly string[] CaptureSuffixes = [CaptureSuffix];

    public static string CapturePath(string recording) => WithoutExtension(recording) + CaptureSuffix;

    public static bool IsCapture(string path) =>
        CaptureSuffixes.Any(suffix => Path.GetFileName(path).EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

    public static string RecordingPath(string capture)
    {
        var fileName = Path.GetFileName(capture);
        var suffix = CaptureSuffixes.FirstOrDefault(s => fileName.EndsWith(s, StringComparison.OrdinalIgnoreCase)) ?? CaptureSuffix;
        var name = fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? fileName[..^suffix.Length] : fileName;
        return Path.Combine(Path.GetDirectoryName(capture) ?? "", $"{name}.{FileExtension}");
    }

    public static string PartialPath(string recording) => recording + ".part";

    public static string NotesPath(string recording) => WithoutExtension(recording) + ".notes.txt";

    public static void KeepNotes(string notes, string recording)
    {
        notes = notes.Trim();
        if (notes.Length == 0) return;
        try
        {
            File.WriteAllText(NotesPath(recording), notes);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static bool TryEncodeOpus(string source, string destination, double? duration, out string? failure)
    {
        var partial = PartialPath(destination);
        long encoded = 0;
        try
        {
            using var file = new WavReader(source);
            if (file.SampleRate != OggOpusEncoder.SampleRate)
            {
                failure = $"{Path.GetFileName(source)} is {file.SampleRate} Hz";
                return false;
            }
            if (file.Frames <= 0)
            {
                failure = $"{Path.GetFileName(source)} has no audio";
                return false;
            }

            var channels = file.Channels;
            using var encoder = new OggOpusEncoder(partial, channels, OpusBitrate);
            var remaining = duration is { } seconds
                ? (long)Math.Round(seconds * OggOpusEncoder.SampleRate, MidpointRounding.AwayFromZero)
                : long.MaxValue;
            var buffer = new float[(1 << 14) * channels];
            while (remaining > 0)
            {
                var frames = (int)Math.Min(file.Read(buffer), remaining);
                if (frames <= 0) break;
                encoder.Append(buffer.AsSpan(0, frames * channels));
                remaining -= frames;
                encoded += frames;
            }
            encoder.Finish();
            if (encoded == 0) throw new InvalidDataException("no audio could be read");
            File.Move(partial, destination, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OggOpusException)
        {
            failure = error.Message;
            try
            {
                File.Delete(partial);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
            }
            return false;
        }
        failure = null;
        return true;
    }

    private static string WithoutExtension(string path) =>
        Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path));
}
