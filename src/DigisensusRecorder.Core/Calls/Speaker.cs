namespace DigisensusRecorder.Core;

public sealed record Speaker(int Number, string? Name, bool NamedByYou)
{
    public static ValueList<Speaker>? Found(IEnumerable<TranscriptSegment> segments)
    {
        var numbers = segments.Where(segment => segment.Channel == TranscriptChannel.Them && segment.Speaker is not null)
            .Select(segment => segment.Speaker!.Value).Distinct().Order().ToList();
        return numbers.Count == 0 ? null : numbers.Select(number => new Speaker(number, null, false)).ToValueList();
    }

    public static string? CleanName(string name)
    {
        var cleaned = name.Trim().Prefix(60);
        return cleaned.Length == 0 ? null : cleaned;
    }
}
