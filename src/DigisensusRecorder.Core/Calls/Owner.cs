namespace DigisensusRecorder.Core;

public enum Owner
{
    You,
    Them,
    Both,
}

public static class OwnerExtensions
{
    public static string RawValue(this Owner owner) => owner switch
    {
        Owner.You => "you",
        Owner.Them => "them",
        _ => "both",
    };

    public static Owner? FromRawValue(string? rawValue) => rawValue switch
    {
        "you" => Owner.You,
        "them" => Owner.Them,
        "both" => Owner.Both,
        _ => null,
    };

    public static string Label(this Owner owner) => owner switch
    {
        Owner.You => L.T("You"),
        Owner.Them => L.T("Them"),
        _ => L.T("Both"),
    };
}
