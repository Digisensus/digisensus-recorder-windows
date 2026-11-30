namespace DigisensusRecorder.Core;

public sealed class AppError(string message) : Exception(message);
