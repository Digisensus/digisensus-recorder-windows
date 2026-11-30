namespace DigisensusRecorder.Audio;

public static class OggOpusChannels
{
    public static void Extract(string source, int index, string destination)
    {
        try
        {
            using var encoder = new OggOpusEncoder(destination, 1, RecordingFile.MonoOpusBitrate);
            var mono = Array.Empty<float>();
            OggOpusDecoder.Decode(source, (samples, frames) =>
            {
                var channels = samples.Length / frames;
                if (index >= channels) throw OggOpusException.Unsupported($"no channel {index}");
                if (mono.Length < frames) mono = new float[frames];
                for (var frame = 0; frame < frames; frame++) mono[frame] = samples[frame * channels + index];
                encoder.Append(mono.AsSpan(0, frames));
            });
            encoder.Finish();
        }
        catch
        {
            File.Delete(destination);
            throw;
        }
    }
}
