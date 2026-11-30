namespace DigisensusRecorder.Audio;

public enum OggOpusFailure
{
    Opus,
    Ogg,
    NotOggOpus,
    Unsupported,
}

public sealed class OggOpusException : Exception
{
    public OggOpusFailure Failure { get; }

    private OggOpusException(OggOpusFailure failure, string message, Exception? inner = null) : base(message, inner)
    {
        Failure = failure;
    }

    public static OggOpusException Opus(string step, Exception inner) =>
        new(OggOpusFailure.Opus, $"The audio couldn't be compressed (Opus: {step}, {inner.Message}).", inner);

    public static OggOpusException Ogg(string step) =>
        new(OggOpusFailure.Ogg, $"The audio file couldn't be written (Ogg: {step}).");

    public static OggOpusException NotOggOpus() =>
        new(OggOpusFailure.NotOggOpus, "This isn't an Ogg Opus file.");

    public static OggOpusException Unsupported(string what) =>
        new(OggOpusFailure.Unsupported, $"This Ogg Opus file isn't supported ({what}).");
}
