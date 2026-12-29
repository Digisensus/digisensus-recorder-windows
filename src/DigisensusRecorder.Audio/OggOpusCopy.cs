namespace DigisensusRecorder.Audio;

public static class OggOpusCopy
{
    public static void Write(string source, string destination, int bitrate, CancellationToken cancellation = default)
    {
        OggOpusEncoder? encoder = null;
        try
        {
            OggOpusDecoder.Decode(source, (samples, frames) =>
            {
                cancellation.ThrowIfCancellationRequested();
                encoder ??= new OggOpusEncoder(destination, samples.Length / frames, bitrate);
                encoder.Append(samples);
            });
            if (encoder is null) throw new InvalidDataException("no audio could be read");
            encoder.Finish();
        }
        catch
        {
            encoder?.Dispose();
            File.Delete(destination);
            throw;
        }
    }
}
