namespace DigisensusRecorder.Audio;

internal sealed class Leveler
{
    private const float BlockSeconds = StereoProcessor.BlockSize / 48_000f;

    private const float TargetDB = -20;
    private const float MaxGainDB = 40;
    private const float MinGainDB = -24;
    private const float AbsoluteGateDB = -66;
    private const float GateMarginDB = 9;
    private const float GainDownDBPerSecond = 30;
    private const float GainUpDBPerSecond = 8;
    private const float InitialGainDBPerSecond = 60;
    private const float LimiterKnee = 0.7f;

    private float gainDB;
    private bool settled;
    private int speechBlocks;
    private float? speechDB;
    private float noiseDB = -60;

    public void Apply(Span<float> block, bool adapt = true)
    {
        var previousGain = gainDB;
        if (adapt) Learn(block);

        var from = MathF.Pow(10, previousGain / 20);
        var to = MathF.Pow(10, gainDB / 20);
        float count = block.Length;
        for (var index = 0; index < block.Length; index++)
        {
            var gain = from + (to - from) * index / count;
            block[index] = Limit(block[index] * gain);
        }
    }

    private void Learn(ReadOnlySpan<float> block)
    {
        var rmsDB = Decibels.Rms(block);

        if (rmsDB < noiseDB)
        {
            noiseDB += (rmsDB - noiseDB) * 0.3f;
        }
        else
        {
            noiseDB += 1.5f * BlockSeconds;
        }

        if (!(rmsDB > AbsoluteGateDB && rmsDB > noiseDB + GateMarginDB)) return;
        var current = speechDB ?? rmsDB;
        var seconds = rmsDB > current ? 0.15f : 2.5f;
        var level = current + (rmsDB - current) * MathF.Min(1, BlockSeconds / seconds);
        speechDB = level;

        var wanted = MathF.Min(MaxGainDB, MathF.Max(MinGainDB, TargetDB - level));
        var rate = !settled ? InitialGainDBPerSecond
            : wanted < gainDB ? GainDownDBPerSecond : GainUpDBPerSecond;
        var step = rate * BlockSeconds;
        gainDB += MathF.Max(-step, MathF.Min(step, wanted - gainDB));
        speechBlocks += 1;
        if (speechBlocks >= 50 && MathF.Abs(wanted - gainDB) < 1) settled = true;
    }

    private static float Limit(float sample)
    {
        var magnitude = MathF.Abs(sample);
        if (!(magnitude > LimiterKnee)) return sample;
        const float headroom = 1 - LimiterKnee;
        var limited = LimiterKnee + headroom * MathF.Tanh((magnitude - LimiterKnee) / headroom);
        return sample < 0 ? -limited : limited;
    }
}
