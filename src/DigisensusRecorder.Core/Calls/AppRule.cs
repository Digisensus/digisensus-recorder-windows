namespace DigisensusRecorder.Core;

public sealed record AppRule(string Key, string Name, string? App, DateTimeOffset? LastUsed, RecordingChoice Choice);
