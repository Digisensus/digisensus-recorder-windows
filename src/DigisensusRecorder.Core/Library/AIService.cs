namespace DigisensusRecorder.Core;

public enum AIService
{
    Digisensus,
    Own,
    Off,
}

public static class AIServiceExtensions
{
    public static IReadOnlyList<AIService> AllCases { get; } = [AIService.Digisensus, AIService.Own, AIService.Off];

    public static string RawValue(this AIService service) => service switch
    {
        AIService.Digisensus => "digisensus",
        AIService.Own => "own",
        _ => "off",
    };

    public static AIService? FromRawValue(string? rawValue) => rawValue switch
    {
        "digisensus" => AIService.Digisensus,
        "own" => AIService.Own,
        "off" => AIService.Off,
        _ => null,
    };

    public static string Label(this AIService service) => service switch
    {
        AIService.Digisensus => L.T("Digisensus FREE"),
        AIService.Own => L.T("Local & Cloud API"),
        _ => L.T("Off"),
    };
}
