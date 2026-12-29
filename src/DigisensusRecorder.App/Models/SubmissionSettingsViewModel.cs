using System.Globalization;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public sealed class SubmissionSettingsViewModel(AISettings settings) : Observable
{
    private const string AsFields = "fields";
    private const string AsJSON = "json";

    private string endpoint = settings.Submission.Endpoint;
    private string largestFile = settings.Submission.LargestMegabytes.ToString(CultureInfo.InvariantCulture);

    public bool IsEnabled
    {
        get => settings.Submission.IsEnabled;
        set
        {
            CommitEndpoint();
            Update(settings.Submission with { IsEnabled = value });
        }
    }

    public bool SubmitsNewCalls
    {
        get => settings.Submission.SubmitsNewCalls;
        set
        {
            CommitEndpoint();
            Update(settings.Submission with { SubmitsNewCalls = value });
        }
    }

    public bool CanSubmitNewCalls => settings.Submission.MovedTo(endpoint).IsReady || SubmitsNewCalls;

    public string Endpoint
    {
        get => endpoint;
        set
        {
            if (Set(ref endpoint, value ?? "")) ChangedAll(nameof(CanSubmitNewCalls), nameof(SendsTokenInTheClear));
        }
    }

    public void CommitEndpoint()
    {
        if (endpoint != settings.Submission.Endpoint) Update(settings.Submission.MovedTo(endpoint));
    }

    public string Token
    {
        get => settings.Submission.Token;
        set => Update(settings.Submission with { Token = value ?? "" });
    }

    public bool SendsTokenInTheClear => ServerAddress.SendsInTheClear(Token, Endpoint);

    public string Payload
    {
        get => settings.Submission.Payload;
        set => Update(settings.Submission with { Payload = value ?? "" });
    }

    public bool PayloadIsInvalid => !SubmissionPayload.IsObject(Payload);

    public IReadOnlyList<PopUpEntry> Formats { get; } =
    [
        PopUpEntry.Item(AsFields, L.T("A form field for each key")),
        PopUpEntry.Item(AsJSON, L.T("One field with the whole JSON")),
    ];

    public string? Format
    {
        get => SendsWholeJSON ? AsJSON : AsFields;
        set
        {
            if (value is not null) Update(settings.Submission with { SendsWholeJSON = value == AsJSON });
        }
    }

    public bool SendsWholeJSON => settings.Submission.SendsWholeJSON;

    public string JSONField
    {
        get => settings.Submission.JSONField;
        set => Update(settings.Submission with { JSONField = value ?? "" });
    }

    public string FileField
    {
        get => settings.Submission.FileField;
        set => Update(settings.Submission with { FileField = value ?? "" });
    }

    public string LargestFile
    {
        get => largestFile;
        set
        {
            if (!Set(ref largestFile, value ?? "")) return;
            if (int.TryParse(largestFile, NumberStyles.None, CultureInfo.InvariantCulture, out var megabytes) && megabytes is > 0 and <= 2000)
            {
                Update(settings.Submission with { LargestMegabytes = megabytes });
            }
        }
    }

    private void Update(SubmissionSettings changed)
    {
        if (changed == settings.Submission) return;
        settings.Submission = changed;
        ChangedAll(nameof(IsEnabled), nameof(Token), nameof(SubmitsNewCalls), nameof(CanSubmitNewCalls), nameof(SendsTokenInTheClear), nameof(PayloadIsInvalid),
            nameof(Format), nameof(SendsWholeJSON));
    }
}
