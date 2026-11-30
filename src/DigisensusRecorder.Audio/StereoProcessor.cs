namespace DigisensusRecorder.Audio;

public sealed class StereoProcessor
{
    public const int BlockSize = 480;
    private const float BlockSeconds = BlockSize / 48_000f;

    private const float LeakMarginDB = 12;
    private const float HoldSeconds = 0.5f;
    private const float DuckDB = -60;
    private const float DuckDownDBPerSecond = 3_000;
    private const float DuckUpDBPerSecond = 1_200;
    private const float EnvelopeReleaseDBPerSecond = 100;
    private const float AbsoluteGateDB = -66;
    private const float GateMarginDB = 9;

    private const int MaxBleedLag = 48_000 / 4;
    private const int LagSearchBlocks = 100;
    private const int LagWindow = 48;
    private const float BleedCorrelation = 0.5f;
    private const float BleedCorrelationHold = 0.35f;
    private const float ToneFlatness = 0.002f;

    private sealed class Side
    {
        public float EnvelopeDB = -100;
        public float NoiseDB = -60;
        public float? SpeechDB;
        public bool Confirmed;
        public int ActiveBlocks;
        public float GainDB;
        public Leveler? Leveler;

        public bool IsActive => ActiveBlocks > 0;

        public bool IsLeak => SpeechDB is not { } speech || !Confirmed || EnvelopeDB - speech < -LeakMarginDB;

        public bool IsTalking => IsActive && !IsLeak;

        public bool Track(float rmsDB)
        {
            EnvelopeDB = MathF.Max(rmsDB, EnvelopeDB - EnvelopeReleaseDBPerSecond * BlockSeconds);
            if (rmsDB < NoiseDB)
            {
                NoiseDB += (rmsDB - NoiseDB) * 0.3f;
            }
            else
            {
                NoiseDB += 1.5f * BlockSeconds;
            }
            var voiced = rmsDB > AbsoluteGateDB && rmsDB > NoiseDB + GateMarginDB;
            if (voiced)
            {
                ActiveBlocks = (int)(HoldSeconds / BlockSeconds);
            }
            else if (ActiveBlocks > 0)
            {
                ActiveBlocks -= 1;
            }
            return voiced;
        }

        public void Learn(float rmsDB, bool otherActive)
        {
            if (!otherActive) Confirmed = true;
            if (SpeechDB is not { } current)
            {
                SpeechDB = rmsDB;
                return;
            }
            if (rmsDB > current)
            {
                SpeechDB = current + (rmsDB - current) * MathF.Min(1, BlockSeconds / 0.4f);
            }
            else if (!IsLeak || !otherActive)
            {
                SpeechDB = current + (rmsDB - current) * MathF.Min(1, BlockSeconds / 6);
            }
        }
    }

    private readonly Side left = new();
    private readonly Side right = new();
    private readonly bool gate;

    private readonly float[] leftHistory = new float[MaxBleedLag + BlockSize];
    private readonly float[] correlations = new float[MaxBleedLag + 1];
    private readonly SpectralFlatness flatness = new(BlockSize);
    private int? bleedLag;
    private int blocksSinceSearch = LagSearchBlocks;
    private bool wasBleed;

    public double LeftSpeechSeconds { get; private set; }
    public double RightSpeechSeconds { get; private set; }

    public StereoProcessor(bool levelling, bool gate)
    {
        this.gate = gate;
        if (levelling)
        {
            left.Leveler = new Leveler();
            right.Leveler = new Leveler();
        }
    }

    public void Process(Span<float> l, Span<float> r)
    {
        if (l.Length != BlockSize || r.Length != BlockSize) throw new ArgumentException("A block is 480 samples.");
        var rmsL = Decibels.Rms(l);
        var rmsR = Decibels.Rms(r);
        var wasActiveL = left.IsActive;
        var wasActiveR = right.IsActive;
        var voicedL = left.Track(rmsL);
        var voicedR = right.Track(rmsR);

        Array.Copy(leftHistory, BlockSize, leftHistory, 0, leftHistory.Length - BlockSize);
        l.CopyTo(leftHistory.AsSpan(leftHistory.Length - BlockSize));
        var bleed = gate && BleedFromSpeakers(r, voicedR);

        if (voicedL) left.Learn(rmsL, wasActiveR);
        if (voicedR && !bleed) right.Learn(rmsR, wasActiveL);

        var talkingL = left.IsTalking;
        var talkingR = right.IsTalking;
        var duckL = gate && talkingR && left.IsLeak;
        var duckR = gate && ((talkingL && right.IsLeak) || bleed);
        if (talkingL && !duckL && flatness.Of(l) >= ToneFlatness) LeftSpeechSeconds += BlockSeconds;
        if (talkingR && !duckR && !bleed && flatness.Of(r) >= ToneFlatness) RightSpeechSeconds += BlockSeconds;
        Apply(left, l, duckL, talkingR);
        Apply(right, r, duckR, talkingL || bleed);
    }

    private bool BleedFromSpeakers(ReadOnlySpan<float> mic, bool voicedR)
    {
        if (!left.IsActive || !voicedR)
        {
            wasBleed = false;
            return false;
        }
        blocksSinceSearch += 1;
        int lowest;
        int highest;
        if (bleedLag is { } known && (blocksSinceSearch < LagSearchBlocks || right.IsTalking))
        {
            lowest = Math.Max(0, known - LagWindow);
            highest = Math.Min(MaxBleedLag, known + LagWindow);
        }
        else
        {
            lowest = 0;
            highest = MaxBleedLag;
            blocksSinceSearch = 0;
        }
        var (lag, correlation) = BestCorrelation(mic, leftHistory, lowest, highest, correlations);
        if (highest - lowest + 1 > 2 * LagWindow + 1 && correlation > BleedCorrelation)
        {
            bleedLag = lag;
        }
        var threshold = wasBleed ? BleedCorrelationHold : BleedCorrelation;
        wasBleed = correlation > threshold;
        return wasBleed;
    }

    private static (int Lag, float Correlation) BestCorrelation(
        ReadOnlySpan<float> block, ReadOnlySpan<float> history, int lowest, int highest, Span<float> scratch)
    {
        var n = block.Length;
        var blockEnergy = VectorMath.Dot(block, block);
        if (!(blockEnergy > 0)) return (lowest, 0);

        var first = history.Length - n - highest;
        var count = highest - lowest + 1;
        for (var index = 0; index < count; index++)
        {
            scratch[index] = VectorMath.Dot(history.Slice(first + index, n), block);
        }

        var energy = VectorMath.Dot(history.Slice(first, n), history.Slice(first, n));
        var best = (Lag: lowest, Correlation: 0f);
        for (var index = 0; index < count; index++)
        {
            if (index > 0)
            {
                var leaving = history[first + index - 1];
                var entering = history[first + index - 1 + n];
                energy += entering * entering - leaving * leaving;
            }
            if (!(energy > 1e-9f)) continue;
            var correlation = MathF.Abs(scratch[index]) / MathF.Sqrt(blockEnergy * energy);
            if (correlation > best.Correlation) best = (highest - index, correlation);
        }
        return best;
    }

    private static void Apply(Side side, Span<float> block, bool duck, bool otherTalking)
    {
        var wanted = duck ? DuckDB : 0;
        var rate = wanted < side.GainDB ? DuckDownDBPerSecond : DuckUpDBPerSecond;
        var step = rate * BlockSeconds;
        var previous = side.GainDB;
        side.GainDB += MathF.Max(-step, MathF.Min(step, wanted - side.GainDB));
        if (previous != 0 || side.GainDB != 0)
        {
            var from = MathF.Pow(10, previous / 20);
            var to = MathF.Pow(10, side.GainDB / 20);
            float count = block.Length;
            for (var index = 0; index < block.Length; index++)
            {
                block[index] *= from + (to - from) * index / count;
            }
        }
        side.Leveler?.Apply(block, adapt: !duck && !otherTalking && !side.IsLeak);
    }
}
