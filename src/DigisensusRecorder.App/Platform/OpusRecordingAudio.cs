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

    public string ExtractChannel(int index, string file, int bitrate)
    {
        var destination = TemporaryFile("channel");
        OggOpusChannels.Extract(file, index, destination, bitrate);
        return destination;
    }

    public string Copy(string file, int bitrate, CancellationToken cancellation)
    {
        var destination = TemporaryFile("upload");
        OggOpusCopy.Write(file, destination, bitrate, cancellation);
        return destination;
    }

    private static string TemporaryFile(string kind) =>
        Path.Combine(Path.GetTempPath(), $"digisensus-{kind}-{Guid.NewGuid():N}.{RecordingFile.FileExtension}");
}
