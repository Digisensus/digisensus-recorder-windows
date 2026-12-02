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
        Assert.Equal(expected, InstallSource.Distribution("windows-direct", "windows", written, [InstallSource.Winget]));

    [Theory]
    [InlineData("aur", "linux-aur")]
    [InlineData("Nix\n", "linux-nix")]
    [InlineData("snap", "linux-snap")]
    [InlineData(null, "linux-direct")]
    [InlineData("", "linux-direct")]
    [InlineData("a", "linux-direct")]
    [InlineData("flat pak", "linux-direct")]
    [InlineData("aur-git", "linux-direct")]
    [InlineData("../etc", "linux-direct")]
    [InlineData("abcdefghijklmnopq", "linux-direct")]
    [InlineData("deb9", "linux-direct")]
    public void WithoutAListAnyPlainNameIsASource(string? written, string expected) =>
        Assert.Equal(expected, InstallSource.Distribution("linux-direct", "linux", written));
}
