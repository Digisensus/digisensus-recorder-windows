namespace DigisensusRecorder.Core.Tests;

public class UploadSizeTests
{
    private const int Limit = 1_000_000;

    private static async Task<(FakeAudio Audio, int Sent)> Submit(int size, double duration, double overshoot = 1)
    {
        var audio = new FakeAudio { FileDuration = duration, CopyOvershoot = overshoot };
        using var world = new World();
        world.Network.AlwaysAnswer(202, """{"id":"j1"}""");
        var client = new TranscriptionClient(
            new TranscriptionSettings { Server = "https://recorder.example", ApiKey = "drk_test" }, world.Http, world.AppVersion, audio)
        {
            LargestUpload = Limit,
        };
        var file = Path.Combine(Path.GetTempPath(), $"upload-{Guid.NewGuid()}.ogg");
        File.WriteAllBytes(file, new byte[size]);
        try
        {
            await client.SubmitAsync(file);
            Assert.Equal(size, new FileInfo(file).Length);
        }
        finally
        {
            File.Delete(file);
        }
        Assert.All(audio.Copies, copy => Assert.False(File.Exists(copy.Path)));
        return (audio, world.Network.Requests[^1].Body.Length);
    }

    [Fact]
    public async Task ARecordingThatFitsIsSentAsItIs()
    {
        var (audio, sent) = await Submit(Limit, 60);
        Assert.Empty(audio.Copies);
        Assert.True(sent > Limit);
    }

    [Fact]
    public async Task ALargerOneIsSentAtTheHighestBitrateThatFits()
    {
        var (audio, sent) = await Submit(Limit * 3, 100);
        Assert.Equal(72_000, Assert.Single(audio.Copies).Bitrate);
        Assert.InRange(sent, Limit * 0.85, Limit);
    }

    [Fact]
    public async Task ACopyThatComesOutTooLargeIsMadeAgain()
    {
        var (audio, sent) = await Submit(Limit * 3, 100, overshoot: 1.4);
        Assert.Equal(2, audio.Copies.Count);
        Assert.InRange(sent, Limit * 0.8, Limit);
    }

    [Fact]
    public async Task ARecordingThatCannotFitIsNotSent()
    {
        var audio = new FakeAudio { FileDuration = 10_000 };
        var error = await Assert.ThrowsAsync<TranscriptionError>(() => SubmitWithoutSending(audio));
        Assert.Equal(TranscriptionError.Kind.TooLarge, error.Reason);
        Assert.Equal(24_000, Assert.Single(audio.Copies).Bitrate);
    }

    [Fact]
    public async Task ALargeFileThatCannotBeReadIsNotSent()
    {
        var error = await Assert.ThrowsAsync<TranscriptionError>(() => SubmitWithoutSending(new FakeAudio { FileDuration = null }));
        Assert.Equal(TranscriptionError.Kind.TooLarge, error.Reason);
    }

    [Fact]
    public async Task AFailedConversionIsNotSentAsItWas() =>
        await Assert.ThrowsAsync<InvalidDataException>(() => SubmitWithoutSending(
            new FakeAudio { FileDuration = 100, DuringCopy = () => throw new InvalidDataException("9 channels") }));

    [Fact]
    public async Task ACancelledUploadStopsConvertingAndSendsNothing()
    {
        using var cancelling = new CancellationTokenSource();
        var audio = new FakeAudio { FileDuration = 100, DuringCopy = cancelling.Cancel };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SubmitWithoutSending(audio, cancelling.Token));
        Assert.Empty(audio.Copies);
    }

    private static async Task SubmitWithoutSending(FakeAudio audio, CancellationToken cancellation = default)
    {
        using var world = new World();
        world.Network.AlwaysAnswer(202, """{"id":"j1"}""");
        var client = new TranscriptionClient(
            new TranscriptionSettings { Server = "https://recorder.example", ApiKey = "drk_test" }, world.Http, world.AppVersion, audio)
        {
            LargestUpload = Limit,
        };
        var file = Path.Combine(Path.GetTempPath(), $"upload-{Guid.NewGuid()}.ogg");
        File.WriteAllBytes(file, new byte[Limit * 3]);
        try
        {
            await client.SubmitAsync(file, cancellation);
        }
        finally
        {
            File.Delete(file);
            Assert.Empty(world.Network.Requests);
            Assert.All(audio.Copies, copy => Assert.False(File.Exists(copy.Path)));
        }
    }
}
