using Aw.Kernel;
using Aw.Sindri.Contracts.Sources;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// Health's Context index card (#1597): one line per context source from GET /sindri/index/status, so a source that isn't pulling and holds
/// nothing can't hide behind another that is; then the concepts: how many, the share citing two or more sources, and what isn't labeled yet; then the context.db store check (#1963).
/// Followed like the other views: read on connect and after every event, never folded.
/// </summary>
/// <param name="api">The API.</param>
/// <param name="clock">For the age of the last commit and last concepts run, and the minutes to a retry.</param>
internal sealed class ContextIndexCardViewModel(ISindriApi api, TimeProvider clock) : ObservableObject
{
    /// <summary>The card's heading.</summary>
    public string Heading { get; } = Labels.ContextIndexCard;

    /// <summary>The lines, one per source and then the concepts'; empty when no source is set up or nothing has been read.</summary>
    public IReadOnlyList<ContextIndexLine> Lines { get; private set => Set(ref field, value); } = [];

    /// <summary>What shows instead of lines: the reading, none-set-up or unreadable words; empty while lines show.</summary>
    public string Message { get; private set => Set(ref field, value); } = Labels.ReadingContextIndex;

    /// <summary>True when there is a message to show.</summary>
    public bool HasMessage => Message.Length > 0;

    /// <summary>The state in a word at the heading's right: "ok" or "needs a look"; empty with no lines.</summary>
    public string Word { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The mark beside <see cref="Word"/> (#4129): the ok check, the attention mark for "needs a look", none with no lines.</summary>
    public StateGlyph Glyph { get; private set => Set(ref field, value); } = StateGlyph.None;

    /// <summary>The embedding backlog as a bar: records with a vector against all of them; null unless both counts are known and there is at least one record.</summary>
    public ContextBacklog? Backlog { get; private set => Set(ref field, value); }

    /// <summary>True when the bar shows.</summary>
    public bool HasBacklog => Backlog is not null;

    /// <summary>Zero known records is distinct from missing or unavailable counts.</summary>
    public string EmptyBacklogText { get; } = Labels.RecordsEmbedded(0, 0);

    /// <summary>True only when both counts are known and zero.</summary>
    public bool IsEmptyBacklog { get; private set => Set(ref field, value); }

    // The newest read's number: an older read that answers late shows nothing over a newer one's.
    private int _reads;

    private bool IsOld(int round, CancellationToken cancellationToken) => round != _reads || cancellationToken.IsCancellationRequested;

    /// <summary>Reads the status and shows it.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal async Task Refresh(Uri url, CancellationToken cancellationToken)
    {
        var round = ++_reads;
        var read = await api.IndexStatus(url, cancellationToken).ConfigureAwait(true);
        if (IsOld(round, cancellationToken))
        {
            return;   // a newer read started, or this one was cancelled: its answer is old
        }

        Apply(read);
    }

    private void Apply(Result<IndexStatusView> read)
    {
        if (read.IsError)
        {
            ApplyUnreadable();
            return;
        }

        var (sources, concepts, store) = (read.Value.Sources, read.Value.Concepts, read.Value.Store);
        IsEmptyBacklog = concepts is { Code: null, Enabled: true, Embedded: 0, Pending: 0 };
        Backlog = BacklogOf(concepts);
        OnChanged(nameof(HasBacklog));
        Lines = sources.Count == 0 ? [] : [.. sources.Select(Line).Concat(ConceptLines(concepts, Backlog is not null)).Concat(StoreLines(store)).Select(t => new ContextIndexLine(t))];
        SetMark(sources.Count == 0, sources.All(static s => !s.NeedsLook) && concepts?.Code is null && (store is null || Is(store.State, "ok")));
        Show(sources.Count == 0 ? Labels.ContextIndexNone : string.Empty);
    }

    private void ApplyUnreadable()
    {
        Lines = [];
        IsEmptyBacklog = false;
        Backlog = null;
        OnChanged(nameof(HasBacklog));
        Word = string.Empty;
        Glyph = StateGlyph.None;
        Show(Labels.ContextIndexUnreadable);
    }

    // The card's word and mark: none without sources, Ok when every source, the concepts and the store read fine, else needs a look.
    private void SetMark(bool empty, bool fine)
    {
        Word = empty ? string.Empty : fine ? Labels.CodeIndexOk : Labels.CodeIndexNeedsLook;
        Glyph = empty ? StateGlyph.None : fine ? StateGlyph.Ok : StateGlyph.Warning;
    }

    private void Show(string message)
    {
        Message = message;
        OnChanged(nameof(HasMessage));
    }

    private static bool Is(string? value, string word) => string.Equals(value, word, StringComparison.Ordinal);

    // A failed read carries zero counts, so its code is checked first; queued groups and records in no concept are normal work, not a look,
    // and so is the last pass's code (SND-CONTEXT-030 while there is no map yet): it is shown, not flagged.
    private IEnumerable<string> ConceptLines(IndexConceptsView? concepts, bool barShows)
    {
        if (concepts is null)
        {
            yield break;
        }

        if (concepts.Code is { } code)
        {
            yield return Labels.ConceptsUnreadable(code);
            yield break;
        }

        if (!concepts.Enabled)
        {
            yield return Labels.ConceptsOff;
            yield break;
        }

        var count = Labels.ConceptsCount(concepts.Concepts, concepts.MultiSource);
        yield return concepts.LastRun is null && string.IsNullOrEmpty(concepts.LastCode)
            ? count
            : count + " · " + Labels.ConceptsLastRun(clock.GetUtcNow() - concepts.LastRun, concepts.LastCode);
        if (!barShows && concepts.Pending is { } pending)
        {
            yield return Labels.ConceptsNotEmbedded(pending);
        }

        yield return Labels.ConceptsQueued(concepts.Queued);
        if (concepts.Embedded is { } embedded)
        {
            yield return Labels.ConceptsUncovered(Math.Max(0, embedded - concepts.Covered), concepts.Coverage);
        }
    }

    private static ContextBacklog? BacklogOf(IndexConceptsView? concepts) =>
        concepts is { Code: null, Enabled: true, Embedded: { } embedded, Pending: { } pending } && embedded + pending > 0
            ? new ContextBacklog(embedded, embedded + pending, Labels.RecordsEmbedded(embedded, embedded + pending))
            : null;

    private static IEnumerable<string> StoreLines(IndexStoreView? store)
    {
        if (store is null)
        {
            yield break;
        }

        yield return Labels.StoreLine(store.Detail);
        if (!Is(store.State, "ok") && !string.IsNullOrEmpty(store.Fix))
        {
            yield return Labels.StoreFix(store.Fix);
        }
    }

    // A source the server flags with its own sentence (#3911) reads that sentence in place of its state; any other reads its name and state.
    private string Line(IndexSourceView source)
    {
        var pass = Pass(source);
        var line = source is { NeedsLook: true, LookWords: { Length: > 0 } words }
            ? words
            : source.Source + ": " + (pass ?? State(source));
        if (source.Records is { } records)
        {
            line += pass is null ? " · " + Labels.ContextRecords(records)
                : ", " + (IsReReading(source) ? Labels.ContextRecords(records) : Labels.ContextRecordsSoFar(records));
        }

        if (source.LastCommit is { } commit)
        {
            return line + " · " + Labels.ContextLastCommit(clock.GetUtcNow() - commit);
        }

        return source.Records is null ? line : line + " · " + Labels.ContextNothingCommitted;
    }

    // A pass the server does not flag reads as progress, not as a pull word: a re-read of stored records (#4084), else a first pass, phase recent or backfill
    // with the backfill not yet complete (#4035, #4138: a finished source reads its state); a failing pull keeps its words. Null for any other source. At the time cap (SND-CONTEXT-059) a pass still reads as its pass: the cap ends a
    // tick, not the pass.
    private static string? Pass(IndexSourceView source) =>
        source.NeedsLook || !(Is(source.Pull, "running") || Is(source.Pull, "idle")) ? null
        : IsReReading(source) ? Labels.ContextSourceReReading
        : !source.Complete && (Is(source.Phase, "recent") || Is(source.Phase, "backfill")) ? Labels.ContextSourceFirstSync
        : null;

    private static bool IsReReading(IndexSourceView source) => source.ReReading is not null;

    private string State(IndexSourceView source) => source.Pull switch
    {
        null => source.Phase ?? Labels.ContextSourceNotStarted,
        "running" => Labels.ContextSourcePulling,
        "idle" => Is(source.LastCode, Labels.ContextCapCode) ? Labels.ContextSourceAtCap : Labels.ContextSourceIdle,
        "backoff" => Labels.ContextSourceRetrying(MinutesToRetry(source.NextTry), source.LastError),
        "failed" => Labels.ContextSourceFailed(source.LastError, source.LastErrorText),
        var other => other,
    };

    private int MinutesToRetry(DateTimeOffset? nextTry) => nextTry is { } at ? Math.Max(1, (int)(at - clock.GetUtcNow()).TotalMinutes) : 1;
}
