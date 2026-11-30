using System.Globalization;

namespace DigisensusRecorder.Core;

public sealed record AgentActivity(DateTimeOffset Date, string Client, string Command, string? Failure)
{
    public Guid Id { get; } = Guid.NewGuid();

    public bool Succeeded => Failure is null;

    public string Detail => $"{Client} · {LocalCalendar.Current.WallClock(Date).ToString("T", CultureInfo.CurrentCulture)}";
}
