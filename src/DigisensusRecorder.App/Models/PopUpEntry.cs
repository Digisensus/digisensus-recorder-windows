using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed record PopUpEntry(string? Id, string Title, bool IsHeader = false, bool IsSeparator = false)
{
    public static PopUpEntry Separator { get; } = new(null, "", IsSeparator: true);

    public bool IsItem => Id is not null;

    public static PopUpEntry Header(string title) => new(null, title, IsHeader: true);

    public static PopUpEntry Item(string id, string title) => new(id, title);
}

public static class ServicePicker
{
    public static IReadOnlyList<PopUpEntry> Entries(IReadOnlyList<AIPurpose> purposes)
    {
        IEnumerable<PopUpEntry> Items(AIPresetPlace place) =>
            AIPreset.Choices(purposes, place).Select(preset => PopUpEntry.Item(preset.Id, preset.Name));
        return
        [
            PopUpEntry.Header(L.T("On this PC")),
            .. Items(AIPresetPlace.ThisComputer),
            PopUpEntry.Header(L.T("Cloud")),
            .. Items(AIPresetPlace.Cloud),
            PopUpEntry.Separator,
            .. Items(AIPresetPlace.Anywhere),
        ];
    }
}
