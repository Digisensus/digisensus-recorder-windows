using DigisensusRecorder.Core;
using Xunit;

namespace DigisensusRecorder.Core.Tests;

public sealed class InstallSourceTests
{
    [Theory]
    [InlineData("winget", "windows-winget")]
    [InlineData(" WinGet ", "windows-winget")]
    [InlineData(null, "windows-direct")]
    [InlineData("", "windows-direct")]
    [InlineData("somewhere", "windows-direct")]
    [InlineData("winget-store", "windows-direct")]
    public void ADistributionNamesAKnownSourceOnly(string? written, string expected) =>
        Assert.Equal(expected, InstallSource.Distribution("windows-direct", "windows", written));
}
