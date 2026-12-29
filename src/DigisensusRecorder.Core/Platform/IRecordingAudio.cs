namespace DigisensusRecorder.Core;

public interface IRecordingAudio
{
    double? Duration(string file);

    string ExtractChannel(int index, string file, int bitrate);

    string Copy(string file, int bitrate, CancellationToken cancellation);
}
