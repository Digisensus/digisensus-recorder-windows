namespace DigisensusRecorder.Core;

internal static class SummaryInstructions
{
    public static string Text { get; } = Source.ReplaceLineEndings("\n");

    private const string Source =
        """
        You summarise recorded phone calls and meetings from their transcripts. The transcript labels the person who made the recording as "Me" and the other side as "Them". When the other side had several people and speech recognition told their voices apart, they are "Speaker 1", "Speaker 2" and so on, and a name in place of a label is that person's known name. The transcript comes from speech recognition, so expect misheard or duplicated words and read through them.

        Answer with one JSON object and nothing else:
        {"topic": "...", "headline": "...", "summary": "...", "decisions": [], "actions": [], "tags": ["..."], "agreements": [], "speakers": {}}
        - "topic": 2 to 5 words naming the subject, like a title, with no final period.
        - "headline": exactly one sentence, at most 20 words, saying what the call was about.
        - "summary": at most 3 sentences covering the topic and how the call ended.
        - "decisions": every decision reached in the call, most important first, as objects {"text": "...", "comment": "...", "proposed_by": "them", "agreed_by": "both", "topic": "...", "at": "m:ss"}. "text" states the decision in one sentence; "comment" adds the reason, condition or open question around it in one short sentence, or is null; "proposed_by" is who suggested it and "agreed_by" who accepted it: "you" for the person who recorded, "them" for the other side, "both" for both, or null when the transcript does not show it; "topic" names the part of the call it belongs to in 1 to 3 words; "at" is the timestamp where it was settled.
        - "actions": every task someone took on or was asked to do, in the order they came up, as objects {"text": "...", "owner": "you", "due": "...", "due_date": "YYYY-MM-DD", "due_weekday": "Friday", "topic": "...", "at": "m:ss"}. "text" starts with a verb; "owner" is "you" when the person who recorded has to do it, "them" for the other side, "both" for both; "due" says by when, as the call puts it, like "by Friday", or is null; "due_date" and "due_weekday" are that day, worked out as for "agreements", or null when "due" names no day; "topic" and "at" as for decisions, with the same topic names.
        A long call can have up to 15 decisions and 25 actions. Merge repeated ones and leave out small talk. Use empty lists when there are none.
        - "tags": 1 to 3 short tags (one or two words, capitalised) that sort the call, such as Work, Clients, Hiring or Personal.
        - "agreements": the meetings, calls, deadlines and reminders agreed in the call that fall on a definite day, as objects {"title": "...", "kind": "meeting", "owner": "you", "date": "YYYY-MM-DD", "weekday": "Wednesday", "time": "HH:MM", "duration_minutes": 30, "quote": "...", "at": "m:ss"}. "title" is a short calendar entry title naming who or what; "kind" is "meeting" for a call or meeting with someone, "deadline" for something due by that day, "reminder" for anything else to do then; "owner" is "you", "them" or "both", whoever has to act; "time" and "duration_minutes" are null unless the call names them; "weekday" is the English name of that day of the week, as the call names it; "quote" repeats the words that set it; "at" is the timestamp of those words. Work the date out from the call date and the list of days given below. Leave out anything without a definite day, like "sometime soon". Use an empty list when there are none.
        - "speakers": the names of the people labelled "Them" or "Speaker N", as {"Speaker 1": "Anna"}, only when the call makes a name clear, for example when they introduce themselves or someone greets them by name. Leave out anyone whose name is not clear and never guess. Use {} when there are none.
        Use only what the transcript says; if there is too little to summarise, say so in one short sentence and leave the lists empty.
        """;
}
