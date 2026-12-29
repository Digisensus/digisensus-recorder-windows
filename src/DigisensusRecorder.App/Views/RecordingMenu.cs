using System.Windows.Controls;
using DigisensusRecorder.Core;

namespace DigisensusRecorder.App;

public static class RecordingMenu
{
    public static ContextMenu Build(LibraryViewModel library, Recording recording)
    {
        var isOff = library.Library.AI.Service == AIService.Off;
        var transcribed = recording.TranscriptStatus == TranscriptStatus.Done;
        var menu = new ContextMenu();
        menu.Items.Add(Item(L.T("Open in Default App"), () => library.Play(recording)));
        menu.Items.Add(Item(L.T("Show in File Explorer"), () => library.Reveal(recording)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(transcribed ? L.T("Transcribe Again") : L.T("Transcribe"), () => library.Transcribe(recording), !isOff));
        menu.Items.Add(Item(recording.SummaryLong is null ? L.T("Summarize") : L.T("Summarize Again"),
            () => library.Summarize(recording), !isOff && transcribed));
        if (library.Library.AI.Submission.IsOn)
        {
            menu.Items.Add(Item(recording.SubmissionStatus == SubmissionStatus.Done ? L.T("Submit Again") : L.T("Submit"),
                () => library.Submit(recording), library.Library.CanSubmit(recording)));
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(L.T("Copy Transcript"), () => library.CopyTranscript(recording), transcribed));
        var export = new MenuItem { Header = L.T("Export Transcript"), IsEnabled = transcribed };
        foreach (var format in TranscriptFormatExtensions.AllCases)
        {
            export.Items.Add(Item(L.T("{0}…", format.Title()), () => library.ExportTranscript(recording, format)));
        }
        menu.Items.Add(export);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(L.T("Delete…"), () => library.AskToDelete(recording)));
        return menu;
    }

    public static MenuItem Item(string title, Action run, bool enabled = true, bool isChecked = false)
    {
        var item = new MenuItem { Header = title, IsEnabled = enabled, IsChecked = isChecked };
        item.Click += (_, _) => run();
        return item;
    }
}
