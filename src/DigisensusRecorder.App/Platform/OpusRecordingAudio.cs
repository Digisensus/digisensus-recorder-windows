using DigisensusRecorder.Audio;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed class OpusRecordingAudio : IRecordingAudio
{
    public double? Duration(string file)
    {
        try
        {
            return OggOpusDecoder.Duration(file);
        }
        catch (Exception error) when (error is IOException or OggOpusException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public string ExtractChannel(int index, string file)
    {
        var destination = Path.Combine(Path.GetTempPath(), $"digisensus-channel-{Guid.NewGuid():N}.{RecordingFile.FileExtension}");
        OggOpusChannels.Extract(file, index, destination);
        return destination;
    }
}
