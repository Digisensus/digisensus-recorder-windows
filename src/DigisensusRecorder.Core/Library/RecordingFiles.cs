using System.Globalization;
using System.Text.RegularExpressions;

namespace DigisensusRecorder.Core;

internal static partial class RecordingFiles
{
    public const string FileExtension = "ogg";

    public static string NotesPath(string recording) =>
        Path.Combine(Path.GetDirectoryName(recording) ?? "", Path.GetFileNameWithoutExtension(recording) + ".notes.txt");

    public static bool IsRecording(string file) =>
        Path.GetExtension(file).TrimStart('.').ToLowerInvariant() == FileExtension;

    public static long Size(string file)
    {
        try
        {
            return new FileInfo(file).Length;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    public static Recording Describe(string file, IRecordingAudio audio, TimeProvider time)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        var startedAt = CreationDate(file) ?? time.GetUtcNow();
        string? label = null;
        if (RecordingName().Match(name) is { Success: true } match)
        {
            if (DateTime.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var stamp))
            {
                startedAt = LocalCalendar.Current.Instant(stamp);
            }
            label = match.Groups[2].Success ? match.Groups[2].Value : null;
        }
        return new Recording
        {
            FileName = Path.GetFileName(file),
            StartedAt = startedAt,
            Duration = audio.Duration(file),
            SourceLabel = label,
            SourceBundleID = null,
            AutoStarted = label is not null,
            Format = Path.GetExtension(file).TrimStart('.').ToLowerInvariant(),
            SizeBytes = Size(file),
            Notes = ReadNotes(file),
            TranscriptStatus = TranscriptStatus.None,
            FileMissing = false,
        };
    }

    public static void RemoveNotes(string file)
    {
        try
        {
            File.Delete(NotesPath(file));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static string? ReadNotes(string file)
    {
        try
        {
            var notes = NotesPath(file);
            return File.Exists(notes) ? File.ReadAllText(notes) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static DateTimeOffset? CreationDate(string file)
    {
        try
        {
            return File.Exists(file) ? new DateTimeOffset(File.GetCreationTimeUtc(file), TimeSpan.Zero) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^rec-(\d{4}-\d{2}-\d{2}_\d{2}-\d{2}-\d{2})(?:-(.+))?$", RegexOptions.Singleline)]
    private static partial Regex RecordingName();
}
