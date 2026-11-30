using System.Globalization;

namespace DigisensusRecorder.Core;

public static class Log
{
    public static string Describe(Exception error) =>
        error is HttpRequestException network
            ? string.Create(CultureInfo.InvariantCulture, $"{network.Message} ({network.HttpRequestError})")
            : $"{error.GetType().Name}: {error.Message}";
}
