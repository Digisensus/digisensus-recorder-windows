namespace DigisensusRecorder.Audio;

public interface IAudioDevice
{
    int Capacity { get; }

    void ThreadStarted();

    void ThreadEnding();

    void Open();

    void Close();

    bool DefaultHasChanged();

    int QueuedFrames();

    void Write(ReadOnlySpan<float> stereo);

    void Start();

    void Stop();

    void Reset();
}
