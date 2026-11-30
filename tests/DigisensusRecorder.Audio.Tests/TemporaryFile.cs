namespace DigisensusRecorder.Audio.Tests;

internal sealed class TemporaryFile : IDisposable
{
    public string Path { get; }

    public TemporaryFile(string name)
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"{Guid.NewGuid():N}-{name}");
    }

    public void Dispose()
    {
        File.Delete(Path);
        File.Delete(Path + ".part");
    }
}
