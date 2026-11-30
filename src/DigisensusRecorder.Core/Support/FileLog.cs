namespace DigisensusRecorder.Core;

public sealed class FileLog(string path, TimeProvider? time = null) : IAppLog
{
    public const string FileName = "Digisensus Recorder.log";
    private const long SizeLimit = 2_000_000;

    private readonly Lock gate = new();
    private readonly TimeProvider time = time ?? TimeProvider.System;
    private bool checkedSize;

    public string Path { get; } = path;

    public void Write(string message)
    {
        var line = $"{DateText.InternetUTC(time.GetUtcNow())} {message}\n";
        lock (gate)
        {
            try
            {
                if (!checkedSize)
                {
                    checkedSize = true;
                    RollOverIfLarge();
                }
                var folder = System.IO.Path.GetDirectoryName(Path);
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                File.AppendAllText(Path, line);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private void RollOverIfLarge()
    {
        var file = new FileInfo(Path);
        if (!file.Exists || file.Length <= SizeLimit) return;
        File.Move(Path, System.IO.Path.ChangeExtension(Path, "old.log"), overwrite: true);
    }
}
