using System.Security.Cryptography;
using System.Text;

namespace DigisensusRecorder.Core.Tests;

public class SummaryParsingTests
{
    [Fact]
    public void ReadsJSONWrappedInReasoningAndFences()
    {
        var answer = """
            <think>Let me think about this call.</think>
            ```json
            {"topic": "Invoice review.", "headline": "They agreed the invoice.", "summary": "Two sentences. Here.",
             "tags": ["#Work", "work", "Clients", "Extra"]}
            ```
            """;
        var summary = SummaryClient.Parse(answer);
        Assert.Equal("Invoice review", summary.Topic);
        Assert.Equal("They agreed the invoice.", summary.Headline);
        Assert.Equal(["Work", "Clients", "Extra"], summary.Tags);
    }

    [Fact]
    public void FallsBackToProse()
    {
        var summary = SummaryClient.Parse("The call was about pricing. They will send a quote on Monday.");
        Assert.Equal("The call was about pricing.", summary.Headline);
        Assert.EndsWith("on Monday.", summary.Summary);
        Assert.Null(summary.Topic);
    }

    [Fact]
    public void RejectsHalfAJSONAnswer()
    {
        var error = Assert.Throws<SummaryError>(() => SummaryClient.Parse("""{"topic": "Pricing", "headline": "They agreed"""));
        Assert.Equal(SummaryError.Kind.CutOff, error.Reason);
    }

    [Fact]
    public void RejectsAnEmptyAnswer()
    {
        var error = Assert.Throws<SummaryError>(() => SummaryClient.Parse("<think>still thinking"));
        Assert.Equal(SummaryError.Kind.EmptyAnswer, error.Reason);
    }

    [Fact]
    public void ReadsAgreementsAndDropsTheUnusable()
    {
        var answer = """
            {"headline": "Pricing call.", "summary": "They agreed on a follow-up.", "agreements": [
             {"title": "Follow-up call with Acme", "kind": "Meeting", "owner": "both", "date": "2026-10-27",
              "time": "9:30", "duration_minutes": "45", "quote": "antradienį pusę dešimtos", "at": "12:41"},
             {"title": "Send the revised offer", "kind": "deadline", "owner": "you", "date": "2026-10-30",
              "time": null, "duration_minutes": 60, "quote": "", "at": 95},
             {"title": "Follow-up call with Acme", "date": "2026-10-27"},
             {"title": "Last week's call", "date": "2026-10-20"},
             {"title": "Impossible day", "date": "2026-02-30"},
             {"title": "", "date": "2026-11-02"},
             {"title": "Sometime", "date": "soon"}
            ]}
            """;
        var recordedAt = Assert.NotNull(Agreement.Date("2026-10-24"));
        var agreements = SummaryClient.Parse(answer, recordedAt).Agreements;
        Assert.Equal(2, agreements.Count);
        var call = agreements[0];
        Assert.True(call.Kind == AgreementKind.Meeting && call.Owner == Owner.Both);
        Assert.True(call.Time == "09:30" && call.DurationMinutes == 45);
        Assert.Equal(761, call.AtSeconds);
        Assert.Equal(Assert.NotNull(Agreement.Date("2026-10-27")).AddHours(9.5), call.Start);
        var offer = agreements[1];
        Assert.True(offer.IsAllDay && offer.DurationMinutes is null);
        Assert.True(offer.Quote is null && offer.AtSeconds == 95);
    }

    [Fact]
    public void TrustsTheWeekdayWhenTheModelMiscountsTheDate()
    {
        var answer = """
            {"headline": "Meeting planned.", "summary": "Next Wednesday at 17:30.", "agreements": [
             {"title": "Susitikimas per Google Meet", "date": "2026-11-03", "weekday": "Wednesday", "time": "17:30"},
             {"title": "Sutarties projektas", "date": "2026-11-06", "weekday": "Friday"},
             {"title": "Skambutis", "date": "2026-11-08", "weekday": "Monday"},
             {"title": "Ataskaita", "date": "2026-11-05", "weekday": "ketvirtadienis"}
            ]}
            """;
        var recordedAt = Assert.NotNull(Agreement.Date("2026-10-25"));
        var days = SummaryClient.Parse(answer, recordedAt).Agreements.Select(agreement => agreement.Day);
        Assert.Equal(["2026-11-04", "2026-11-06", "2026-11-02", "2026-11-05"], days);
    }

    [Fact]
    public void ReadsDecisionsAndActionsWithTheirDetails()
    {
        var answer = """
            {"headline": "Rollout planned.", "summary": "Two waves.",
             "decisions": [
              {"text": "Pilot starts with 8 reps", "comment": "Full rollout after a review.", "proposed_by": "them",
               "agreed_by": "Both", "topic": "Rollout", "at": "3:04"},
              {"text": "pilot starts with 8 reps", "comment": null},
              {"text": "  ", "comment": "nothing decided"}
             ],
             "actions": [
              {"text": "Send the CRM export sample", "owner": "You", "due": "by Friday", "topic": "CRM", "at": "1:02:41"},
              {"text": "Share the list of pilot users", "owner": "someone", "due": null}
             ]}
            """;
        var summary = SummaryClient.Parse(answer);
        Assert.Equal(
            [new Decision("Pilot starts with 8 reps", "Full rollout after a review.", Owner.Them, Owner.Both, "Rollout", 184)],
            summary.Decisions);
        Assert.Equal(
        [
            new ActionItem("Send the CRM export sample", Owner.You, "by Friday", Topic: "CRM", AtSeconds: 3761),
            new ActionItem("Share the list of pilot users"),
        ], summary.Actions);
    }

    [Fact]
    public void ActionDueDatesFollowTheWeekdayAndSkipThePast()
    {
        var answer = """
            {"headline": "Tasks.", "summary": "Some tasks.", "actions": [
             {"text": "Send the offer", "due": "by Friday", "due_date": "2026-10-29", "due_weekday": "Friday"},
             {"text": "Fix the invoice", "due": "last week", "due_date": "2026-10-20"},
             {"text": "Call back", "due": "soon", "due_date": null}
            ]}
            """;
        var recordedAt = Assert.NotNull(Agreement.Date("2026-10-27"));
        var actions = SummaryClient.Parse(answer, recordedAt).Actions;
        Assert.Equal(["2026-10-30", null, null], actions.Select(action => action.DueDate));
        Assert.Equal(["by Friday", "last week", "soon"], actions.Select(action => action.Due));
    }

    [Fact]
    public void ASummaryWithoutAgreementsStillParses()
    {
        var summary = SummaryClient.Parse("""{"headline": "Short call.", "summary": "Nothing agreed."}""");
        Assert.Empty(summary.Agreements);
    }

    [Fact]
    public void GivesTheModelTheCallDateAndTheDaysAfter()
    {
        var calendar = new LocalCalendar(TimeZoneInfo.FindSystemTimeZoneById("Europe/Vilnius"));
        var recordedAt = calendar.Instant(new DateTime(2026, 10, 24, 14, 5, 0));
        var context = SummaryClient.CallDateContext(recordedAt, calendar);
        Assert.StartsWith("The call was recorded on Saturday 2026-10-24 at 14:05.", context);
        Assert.Contains("Sun 2026-10-25, Mon 2026-10-26", context);
        Assert.EndsWith("Sat 2026-11-14.", context);
    }

    [Fact]
    public void TheInstructionsAreTheOnesTheMacAppSends()
    {
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(SummaryClient.Instructions)));
        Assert.Equal("098ad45b64d926c905b9131f2ca4887a0c8bfbd50cc16e455ef2f624f602da3f", digest);
        Assert.StartsWith("You summarise recorded phone calls and meetings from their transcripts. The transcript labels the person", SummaryClient.Instructions);
        Assert.EndsWith("say so in one short sentence and leave the lists empty.", SummaryClient.Instructions);
    }

    [Theory]
    [InlineData("Dr. Smith called. Then left.", "Dr.")]
    [InlineData("Price is 3.5 eur. ok then. Fine!", "Price is 3.5 eur. ok then.")]
    [InlineData("Hello!? What now... and then. Next", "Hello!?")]
    [InlineData("Line one\nLine two. Three", "Line one")]
    [InlineData("Kaina 5 tūkst. eurų. Gerai.", "Kaina 5 tūkst. eurų.")]
    [InlineData("No sentence end here", "No sentence end here")]
    public void TheHeadlineOfAProseAnswerIsItsFirstSentence(string prose, string headline)
    {
        Assert.Equal(headline, SummaryClient.Parse(prose).Headline);
    }

    [Fact]
    public void OddValuesFromModelsAreTolerated()
    {
        var summary = SummaryClient.Parse("""
            Here you go: {"headline": "", "summary": " Budget agreed. Next call on Friday. ", "topic": 5,
             "tags": ["a very long tag that goes past the limit", 7, "  "],
             "decisions": "none", "actions": [{"text": "Call", "at": -5}, {"text": "Mail", "at": "1:xx"}, "junk"],
             "agreements": [{"title": "Demo", "date": "2026-10-27", "time": "25:00", "duration_minutes": 9000, "kind": "party"},
                            {"title": "Workshop", "date": "2026-10-28", "time": "10:00", "duration_minutes": 2.9}]} Thanks!
            """);
        Assert.Equal("Budget agreed.", summary.Headline);
        Assert.Equal("Budget agreed. Next call on Friday.", summary.Summary);
        Assert.Null(summary.Topic);
        Assert.Equal(["a very long tag that goe"], summary.Tags);
        Assert.Empty(summary.Decisions);
        Assert.Equal([0, null], summary.Actions.Select(action => action.AtSeconds));
        Assert.True(summary.Agreements[0].Time is null && summary.Agreements[0].Kind == AgreementKind.Deadline && summary.Agreements[0].DurationMinutes is null);
        Assert.True(summary.Agreements[1].Kind == AgreementKind.Meeting && summary.Agreements[1].DurationMinutes == 5);
    }
}
