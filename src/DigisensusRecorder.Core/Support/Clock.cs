using System.Globalization;

namespace DigisensusRecorder.Core;

public static class Clock
{
    public static string Text(double interval)
    {
        var seconds = (long)interval;
        return seconds >= 3600
            ? string.Create(CultureInfo.InvariantCulture, $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}");
    }
}
