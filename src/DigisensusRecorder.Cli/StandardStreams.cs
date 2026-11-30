using System.Text;

namespace DigisensusRecorder.Cli;

internal static class StandardStreams
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static void UseUtf8()
    {
        if (Console.IsOutputRedirected && Console.IsErrorRedirected) return;
        try
        {
            Console.OutputEncoding = Utf8;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static TextReader Input() => new StreamReader(Console.OpenStandardInput(), Utf8);

    public static TextWriter Output() => Writer(Console.OpenStandardOutput());

    public static TextWriter Error() => Writer(Console.OpenStandardError());

    private static StreamWriter Writer(Stream stream) => new(stream, Utf8) { AutoFlush = true, NewLine = "\n" };
}
