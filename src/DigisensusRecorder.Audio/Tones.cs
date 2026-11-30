namespace DigisensusRecorder.Audio;

public static class Tones
{
    private const double SampleRate = StereoWriter.SampleRate;

    public static float[] Tone(double frequency, double amplitude, double seconds)
    {
        var samples = new float[(int)(SampleRate * seconds)];
        for (var frame = 0; frame < samples.Length; frame++)
        {
            samples[frame] = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * frame / SampleRate));
        }
        return samples;
    }

    public static float[] Chime()
    {
        var secondNote = (int)(SampleRate * 0.15);
        var samples = new float[(int)(SampleRate * 0.9)];
        for (var frame = 0; frame < samples.Length; frame++)
        {
            var first = Bell(880, frame / SampleRate);
            var second = frame < secondNote ? 0 : Bell(1_318.5, (frame - secondNote) / SampleRate);
            samples[frame] = first + second;
        }
        return samples;
    }

    private static float Bell(double frequency, double time) =>
        (float)(0.1 * Math.Min(time / 0.005, 1) * Math.Exp(-time * 7) * Math.Sin(2 * Math.PI * frequency * time));
}
