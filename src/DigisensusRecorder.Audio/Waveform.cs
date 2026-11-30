namespace DigisensusRecorder.Audio;

public static class Waveform
{
    public const int Lanes = 2;
    private const int FramesPerWorker = 60 * OggOpusStream.SampleRate;
    private const int MostWorkers = 4;
    private const int ChunkFrames = 9600;
    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(250);

    public static float[][] Empty => [[], []];

    public static float[][] Peaks(string path, int bins, CancellationToken cancellation = default, Action<float[][]>? onProgress = null) =>
        Peaks(path, bins, cancellation, onProgress, ProgressInterval);

    internal static float[][] Peaks(string path, int bins, CancellationToken cancellation, Action<float[][]>? onProgress, TimeSpan progressInterval)
    {
        try
        {
            long length;
            using (var stream = new OggOpusStream(path)) length = stream.Length;
            if (length <= 0 || bins <= 0) return Empty;

            var peaks = new[] { new float[bins], new float[bins] };
            var framesPerBin = Math.Max(1, length / (double)bins);
            var workers = (int)Math.Clamp(length / FramesPerWorker, 1, Math.Min(MostWorkers, Environment.ProcessorCount));
            var progress = onProgress is null ? null : new Progress(peaks, onProgress, progressInterval);
            Parallel.For(0, workers, new ParallelOptions { CancellationToken = cancellation, MaxDegreeOfParallelism = workers }, worker =>
            {
                var firstBin = (int)((long)bins * worker / workers);
                var endBin = (int)((long)bins * (worker + 1) / workers);
                Measure(path, peaks, framesPerBin, firstBin, endBin, length, cancellation, progress);
            });
            return peaks;
        }
        catch (Exception error) when (IsExpected(error))
        {
            return Empty;
        }
    }

    public static int PlayedBars(int bars, double progress)
    {
        if (!(progress > 0)) return 0;
        return (int)Math.Min(bars, Math.Ceiling(progress * bars));
    }

    public static float BarPeak(IReadOnlyList<float> peaks, int bar, int bars)
    {
        var from = (int)((long)bar * peaks.Count / bars);
        var to = Math.Min(peaks.Count, Math.Max(from + 1, (int)((long)(bar + 1) * peaks.Count / bars)));
        var peak = 0f;
        for (var index = from; index < to; index++) peak = Math.Max(peak, peaks[index]);
        return peak;
    }

    public static double BarHeight(float peak, double laneHeight) =>
        peak > 0 ? Math.Max(2, Math.Sqrt(Math.Min(peak, 1f)) * laneHeight) : 2;

    private static bool IsExpected(Exception error) => error switch
    {
        AggregateException several => several.InnerExceptions.All(IsExpected),
        _ => error is OggOpusException or IOException or UnauthorizedAccessException or OperationCanceledException,
    };

    private static void Measure(
        string path, float[][] peaks, double framesPerBin, int firstBin, int endBin, long length,
        CancellationToken cancellation, Progress? progress)
    {
        if (endBin <= firstBin) return;
        var bins = peaks[0].Length;
        var from = firstBin == 0 ? 0 : (long)Math.Ceiling(firstBin * framesPerBin);
        var to = endBin == bins ? length : (long)Math.Ceiling(endBin * framesPerBin);
        using var stream = new OggOpusStream(path);
        var channels = stream.Channels;
        var chunk = new float[ChunkFrames * channels];
        stream.Seek(from);
        var position = from;
        while (position < to)
        {
            cancellation.ThrowIfCancellationRequested();
            var frames = stream.Read(chunk.AsSpan(0, (int)Math.Min(ChunkFrames, to - position) * channels));
            if (frames == 0) break;
            for (var frame = 0; frame < frames; frame++)
            {
                var bin = Math.Clamp((int)((position + frame) / framesPerBin), firstBin, endBin - 1);
                for (var lane = 0; lane < Lanes; lane++)
                {
                    var sample = Math.Abs(chunk[frame * channels + Math.Min(lane, channels - 1)]);
                    if (sample > peaks[lane][bin]) peaks[lane][bin] = sample;
                }
            }
            position += frames;
            progress?.Report();
        }
    }

    private sealed class Progress(float[][] peaks, Action<float[][]> onProgress, TimeSpan interval)
    {
        private readonly object gate = new();
        private long lastReport = Environment.TickCount64;

        public void Report()
        {
            lock (gate)
            {
                var now = Environment.TickCount64;
                if (now - lastReport < interval.TotalMilliseconds) return;
                lastReport = now;
                onProgress([(float[])peaks[0].Clone(), (float[])peaks[1].Clone()]);
            }
        }
    }
}
