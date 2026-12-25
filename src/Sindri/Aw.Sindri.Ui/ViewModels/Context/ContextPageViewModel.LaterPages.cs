using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>
/// The concepts past the first page (<see cref="ContextPageViewModel"/>, continued): read behind the drawn cards, one page after another, and added as each arrives.
/// The read stops when the page is left, another repo is picked or the concepts are read anew; what it did not read waits under a cursor.
/// </summary>
internal sealed partial class ContextPageViewModel
{
    // SND-CONTEXT-006: the cursor isn't from the map that is current now.
    private const string StaleCursorCode = "SND-CONTEXT-006";

    private readonly List<ContextConcept> _pagedConcepts = [];
    private CancellationTokenSource? _laterRead;
    private string? _laterCursor;
    private string? _laterFailure;
    private bool _away;

    // Pages are missing and nobody is reading them.
    private bool HasUnreadPages => _laterCursor is not null && _laterRead is null;

    /// <summary>The page was left: the read of the later pages stops, and goes on at the next visit.</summary>
    internal void Left()
    {
        _away = true;
        StopLaterRead();
    }

    private void StopLaterRead()
    {
        _laterRead?.Cancel();
        _laterRead = null;
    }

    private void ForgetLaterPages()
    {
        StopLaterRead();
        (_laterCursor, _laterFailure) = (null, null);
        _pagedConcepts.Clear();
    }

    private void NoteLaterPages(ContextConceptsView first)
    {
        _laterCursor = first.Next is { Length: > 0 } next ? next : null;
        _pagedConcepts.AddRange(first.Concepts ?? []);
    }

    // Back on the page: a newer map starts over, else the read goes on from where it stopped.
    private async Task ResumeLaterPages(CancellationToken cancellationToken)
    {
        if (OpenedConceptId is null)
        {
            await ReadConceptsIfNewer(cancellationToken).ConfigureAwait(true);
        }

        if (HasUnreadPages && Ports.ApiUrl() is { } api)
        {
            await ReadLaterPages(api, cancellationToken).ConfigureAwait(true);
        }
    }

    // Retry: the missing pages from the failed one on; when the map moved meanwhile, every page of the new one, swapped in place.
    private async Task RetryLaterPages(CancellationToken cancellationToken)
    {
        if (Ports.ApiUrl() is not { } api || _laterRead is not null)
        {
            return;
        }

        if (string.Equals(_laterFailure, StaleCursorCode, StringComparison.Ordinal))
        {
            await ReloadConcepts(api, cancellationToken).ConfigureAwait(true);
            await ReadPins(api, cancellationToken).ConfigureAwait(true);
            return;
        }

        await ReadLaterPages(api, cancellationToken).ConfigureAwait(true);
    }

    private async Task ReadLaterPages(Uri api, CancellationToken cancellationToken)
    {
        if (_away || _laterCursor is null || _laterRead is not null)
        {
            return;
        }

        using var reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _laterRead = reading;
        Concepts.ReadingMore();
        try
        {
            await ReadUntilLast(api, reading).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (reading.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // stopped by leaving the page or by a newer read: what is drawn stays
        }
        finally
        {
            if (ReferenceEquals(_laterRead, reading))
            {
                _laterRead = null;
            }
        }
    }

    private async Task ReadUntilLast(Uri api, CancellationTokenSource reading)
    {
        var asked = new HashSet<string>(StringComparer.Ordinal);
        var more = true;
        while (more && _laterCursor is { } cursor)
        {
            if (!asked.Add(cursor))
            {
                Concepts.ReadingMoreFailed(SindriUiErrors.BadAnswer.Code);   // a server that names a page again would be asked for ever
                return;
            }

            more = await ReadLaterPage(api, cursor, reading).ConfigureAwait(true);
        }

        if (_laterCursor is null && !reading.IsCancellationRequested)
        {
            await ShowSuggestedOfAll(reading.Token).ConfigureAwait(true);
        }
    }

    // One page onto the cards; false ends the read (it was stopped, or the page failed).
    private async Task<bool> ReadLaterPage(Uri api, string cursor, CancellationTokenSource reading)
    {
        var page = await Ports.Api.ContextConcepts(api, new ConceptsQuery(_repo ?? string.Empty, cursor), reading.Token).ConfigureAwait(true);
        if (reading.IsCancellationRequested)
        {
            return false;
        }

        if (page.IsError)
        {
            _laterFailure = page.Error.Code;
            Concepts.ReadingMoreFailed(page.Error.Code);
            return false;
        }

        (_laterFailure, _laterCursor) = (null, page.Value.Next is { Length: > 0 } next ? next : null);
        _pagedConcepts.AddRange(page.Value.Concepts ?? []);
        Concepts.Append(page.Value);
        if (Concepts.SearchActive)
        {
            Concepts.KeepAlso(Concepts.Matching(AnchorText.Trim()));
        }

        ChangedConcepts();
        return true;
    }

    // "N new suggested pages" is worked out over every concept at once (a repo's first read sets its baseline), so it waits for the last page.
    private async Task ShowSuggestedOfAll(CancellationToken cancellationToken)
    {
        var all = new ContextConceptsView(1, _repo, "ok", _conceptsVersion, [.. _pagedConcepts], Other: null, Links: null, Next: null);
        if (await ReadSuggestedSeen(all, cancellationToken).ConfigureAwait(true) is { Count: > 0 } counts)
        {
            Concepts.SetNewSuggested(counts);
        }
    }

    // Every page of the concepts, joined: the first page's state and Other, the concepts of all. A page that fails fails the whole read, so a drawn map is never swapped for a part.
    private async Task<Result<ContextConceptsView>> ReadConcepts(Uri api, CancellationToken cancellationToken)
    {
        var repo = _repo ?? string.Empty;
        var first = await Ports.Api.ContextConcepts(api, new ConceptsQuery(repo), cancellationToken).ConfigureAwait(true);
        if (first.IsError)
        {
            return first;
        }

        var concepts = new List<ContextConcept>(first.Value.Concepts ?? []);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var next = first.Value.Next; next is { Length: > 0 } && seen.Add(next);)
        {
            var page = await Ports.Api.ContextConcepts(api, new ConceptsQuery(repo, next), cancellationToken).ConfigureAwait(true);
            if (page.IsError)
            {
                return page;
            }

            concepts.AddRange(page.Value.Concepts ?? []);
            next = page.Value.Next;
        }

        return first.Value with { Concepts = concepts, Next = null };
    }
}
