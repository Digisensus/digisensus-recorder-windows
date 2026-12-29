namespace DigisensusRecorder.Core;

public sealed partial class LibraryStore
{
    private static readonly double[] SubmissionRetryDelays = [30, 120, 600];

    private readonly Dictionary<long, (CancellationTokenSource Job, Uri? Url)> submissionJobs = [];
    private bool isDisposed;

    public bool CanSubmit(Recording recording) =>
        AI.Submission.IsOn && recording.SubmissionStatus != SubmissionStatus.Pending && !Locked(() => processing.ContainsKey(recording.RowID));

    public async Task SubmitAsync(Recording recording, bool retrying = false)
    {
        if (recording.Id is not { } id) return;
        var job = new CancellationTokenSource();
        SubmissionSettings settings;
        lock (gate)
        {
            settings = AI.Submission;
            if (!settings.IsOn || processing.ContainsKey(id) || !submissionJobs.TryAdd(id, (job, settings.Url))) return;
        }
        try
        {
            if (TryDatabase(() => database.StartSubmission(id)) is not { } key) return;
            var error = await SendAsync(recording, settings, key, retrying ? SubmissionRetryDelays : [], job.Token);
            TryDatabase(() => database.FinishSubmission(id, error?.Message, time.GetUtcNow()));
            log.Write($"submitting {recording.FileName}: {(error is null ? "ok" : $"failed, {Log.Describe(error)}")}");
        }
        catch (OperationCanceledException)
        {
            if (Locked(() => !isDisposed && !submissionJobs.ContainsKey(id)))
            {
                TryDatabase(() => database.FinishSubmission(id, SubmissionError.Interrupted, time.GetUtcNow()));
            }
        }
        finally
        {
            lock (gate)
            {
                if (submissionJobs.GetValueOrDefault(id).Job == job) submissionJobs.Remove(id);
            }
        }
    }

    private async Task<Exception?> SendAsync(
        Recording recording, SubmissionSettings settings, string key, IReadOnlyList<double> delays, CancellationToken cancellation)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await new SubmissionClient(settings, http, audio, log).SubmitAsync(recording, PathOf(recording), key, cancellation);
                return null;
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                if (attempt >= delays.Count || !SubmissionError.MayPass(error)) return error;
                log.Write($"submitting {recording.FileName} failed, trying again: {Log.Describe(error)}");
            }
            await Task.Delay(TimeSpan.FromSeconds(delays[attempt]), time, cancellation);
            settings = AI.Submission;
            if (settings is not { IsOn: true, SubmitsNewCalls: true }) return SubmissionError.Stopped();
        }
    }

    private Task SubmitNewCall(long id) =>
        AI.Submission.SubmitsNewCalls && database.Recording(id) is { } saved
            ? SubmitAsync(saved, retrying: true)
            : Task.CompletedTask;

    private void CancelSubmission(long id) => StopSubmitting((submitted, _) => submitted == id);

    private void StopSubmittingWhenItMust()
    {
        var settings = AI.Submission;
        StopSubmitting((_, url) => !settings.IsEnabled || settings.Url != url);
    }

    private void StopSubmitting(Func<long, Uri?, bool> stops)
    {
        List<CancellationTokenSource> stopped = [];
        lock (gate)
        {
            foreach (var (id, (job, url)) in submissionJobs.ToList())
            {
                if (!stops(id, url)) continue;
                submissionJobs.Remove(id);
                stopped.Add(job);
            }
        }
        foreach (var job in stopped) job.Cancel();
    }
}
