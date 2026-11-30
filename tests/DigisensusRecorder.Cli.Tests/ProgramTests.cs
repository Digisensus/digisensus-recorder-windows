using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.Cli.Tests;

public class ProgramTests
{
    private sealed record Finished(int ExitCode, byte[] Output, string Error);

    private static async Task<Finished> Recorder(string input, params string[] arguments)
    {
        var executable = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "recorder.exe" : "recorder");
        var start = new ProcessStartInfo(executable)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        start.Environment["DOTNET_ROOT"] = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));

        using var process = Process.Start(start) ?? throw new InvalidOperationException("recorder did not start");
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var output = new MemoryStream();
        var copied = process.StandardOutput.BaseStream.CopyToAsync(output, limit.Token);
        var error = process.StandardError.ReadToEndAsync(limit.Token);
        await process.StandardInput.BaseStream.WriteAsync(Encoding.UTF8.GetBytes(input), limit.Token);
        process.StandardInput.Close();
        await process.WaitForExitAsync(limit.Token);
        await copied;
        return new Finished(process.ExitCode, output.ToArray(), await error);
    }

    [Fact]
    public async Task WithoutACommandTheProgramPrintsItsUsageAndExitsWith64()
    {
        var finished = await Recorder("");

        Assert.Equal(64, finished.ExitCode);
        Assert.Empty(finished.Output);
        Assert.Equal(CommandLine.Usage, finished.Error);
    }

    [Fact]
    public async Task AsAnMcpServerItSpeaksUtf8LinesOnStandardOutputUntilInputEnds()
    {
        var finished = await Recorder(
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","clientInfo":{"name":"tests"}}}""" + "\n"
            + """{"jsonrpc":"2.0","method":"notifications/initialized"}""" + "\n"
            + """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""" + "\n",
            "mcp");

        Assert.Equal(0, finished.ExitCode);
        Assert.Equal("", finished.Error);
        Assert.DoesNotContain((byte)'\r', finished.Output);
        Assert.NotEqual(0xEF, finished.Output[0]);
        var text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(finished.Output);
        var replies = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, replies.Length);
        Assert.Contains("“Me” is the user", AgentJson.Text(Assert.NotNull(AgentJson.Member(Assert.NotNull(AgentJson.Object(replies[0])), "result")), "instructions"));
        Assert.Equal(11, Assert.NotNull(AgentJson.Member(Assert.NotNull(AgentJson.Member(Assert.NotNull(AgentJson.Object(replies[1])), "result")), "tools")).GetArrayLength());
    }
}
