using DigisensusRecorder.Core;
using Xunit;

namespace DigisensusRecorder.Core.Tests;

public class AppImageRunTests : IDisposable
{
    private readonly string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"appimage-{Guid.NewGuid():N}")).FullName;
    private readonly string image;
    private readonly string mount;

    public AppImageRunTests()
    {
        image = Path.Combine(folder, "Digisensus Recorder.AppImage");
        File.WriteAllText(image, "image");
        mount = Directory.CreateDirectory(Path.Combine(folder, "mount")).FullName;
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string Program => Path.Combine(mount, "usr", "lib", "digisensus-recorder") + Path.DirectorySeparatorChar;

    [Fact]
    public void AProgramInsideTheMountRunsFromTheImage()
    {
        var run = AppImageRun.From(image, mount, Program);

        Assert.NotNull(run);
        Assert.Equal(image, run.Image);
        Assert.Equal(mount, run.Mount);
    }

    [Fact]
    public void AMountReachedThroughALinkCounts()
    {
        var link = Path.Combine(folder, "link");
        Directory.CreateSymbolicLink(link, mount);

        Assert.NotNull(AppImageRun.From(image, link, Program));
    }

    [Fact]
    public void AnImageNamedByAnotherProgramIsNotOurs()
    {
        var other = Directory.CreateDirectory(Path.Combine(folder, "mount-of-another-app")).FullName;

        Assert.Null(AppImageRun.From(image, other, Program));
        Assert.Null(AppImageRun.From(image, mount, Path.Combine(folder, "mount-elsewhere", "usr")));
    }

    [Theory]
    [InlineData(null, "/tmp/mount")]
    [InlineData("", "/tmp/mount")]
    [InlineData("/tmp/app.AppImage", null)]
    [InlineData("/tmp/app.AppImage", "")]
    [InlineData("app.AppImage", "/tmp/mount")]
    [InlineData("/tmp/app.AppImage", "mount")]
    public void WithoutBothPathsThereIsNoImage(string? named, string? mounted)
    {
        Assert.Null(AppImageRun.From(named, mounted, "/tmp/mount/usr/lib/"));
    }

    [Fact]
    public void AnImageThatIsGoneIsNotUsed()
    {
        Assert.Null(AppImageRun.From(Path.Combine(folder, "gone.AppImage"), mount, Program));
    }
}
