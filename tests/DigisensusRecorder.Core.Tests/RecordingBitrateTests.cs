namespace DigisensusRecorder.Core.Tests;

public class RecordingBitrateTests
{
    [Fact]
    public void IsSixtyFourUntilAnOfferedBitrateIsChosen()
    {
        var settings = new InMemorySettingsStore();
        Assert.Equal(64, RecordingBitrate.Chosen(settings));
        foreach (var choice in new[] { 32, 64, 128, 256 })
        {
            RecordingBitrate.Choose(choice, settings);
            Assert.Equal(choice, RecordingBitrate.Chosen(settings));
        }
        RecordingBitrate.Choose(7, settings);
        Assert.Equal(64, RecordingBitrate.Chosen(settings));
    }

    [Fact]
    public void SizesPerHour() =>
        Assert.Equal([14, 29, 58, 115], RecordingBitrate.Choices.Select(RecordingBitrate.MegabytesPerHour));
}
