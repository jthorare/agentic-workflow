using Aw.Kernel;
using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The Workflows page (<see cref="WorkflowsPageViewModel"/>, continued): what Run now asks for before it starts a run (issue 6397).</summary>
internal sealed partial class WorkflowsPageViewModel
{
    /// <summary>The open Run now form; null when Run now has asked for nothing.</summary>
    public RunInputViewModel? RunInput { get; private set { Set(ref field, value); OnChanged(nameof(HasRunInput)); } }

    public bool HasRunInput => RunInput is not null;

    internal void CloseRunInput() => RunInput = null;

    /// <summary>The form's Start run: sends what it holds, once. Nothing is sent while the form can't be sent.</summary>
    internal async Task StartWithInput(CancellationToken cancellationToken)
    {
        if (RunInput is not { CanStart: true } form || Runs.IsStarting || !string.Equals(form.Slug, Runs.Slug, StringComparison.Ordinal))
        {
            return;
        }

        // a refused start keeps the form, so nothing typed is lost
        if (await Start(form.Revision, form.ReopenRunPage, form.Payload(), cancellationToken).ConfigureAwait(true) && ReferenceEquals(RunInput, form))
        {
            RunInput = null;
        }
    }

    // Run now, Run revision N once and Retry: the revision's own read says whether it takes anything. One that takes nothing starts at once.
    private async Task AskOrStart(int? revision, bool reopenRunPage, CancellationToken cancellationToken)
    {
        if (AskUrl(revision) is not { } url)
        {
            return;
        }

        var slug = Runs.Slug;
        var read = await ShownAt(url, slug, revision, cancellationToken).ConfigureAwait(true);
        if (!string.Equals(Runs.Slug, slug, StringComparison.Ordinal))
        {
            return;   // the page moved to another workflow meanwhile
        }

        if (read is { IsError: true } refused)
        {
            Runs.Note(Labels.WfRunNowRefused(refused.Error));
            return;
        }

        var shown = read?.Value;
        if (shown?.PayloadReads is not { } reads || !Takes(reads))
        {
            _ = await Start(revision, reopenRunPage, payload: null, cancellationToken).ConfigureAwait(true);
            return;
        }

        SetLevel(Level.Runs);   // Retry on the run page: the form is on the runs page
        var form = new RunInputViewModel(slug, revision, reopenRunPage, reads, shown.Spec);
        RunInput = form;
        if (form.HasCardPicker)
        {
            await OfferCards(form, url, cancellationToken).ConfigureAwait(true);
        }
    }

    // where to ask; null when no run can start now, or the form for this run is open already with what was typed
    private Uri? AskUrl(int? revision)
    {
        var open = RunInput is { } form && form.Revision == revision && string.Equals(form.Slug, Runs.Slug, StringComparison.Ordinal);
        return !open && !Runs.IsStarting && Runs.CanRun && Runs.Slug.Length > 0 ? _url : null;
    }

    // the read of the revision about to run: the one on screen, or that revision's own when the page shows another
    private async Task<Result<WorkflowView>?> ShownAt(Uri url, string slug, int? revision, CancellationToken cancellationToken)
    {
        var shown = Runs.Shown;
        if ((revision ?? shown?.ActiveRevision) is { } target && shown?.Revision != target)
        {
            return await Api.WorkflowAt(url, slug, target, cancellationToken).ConfigureAwait(true);
        }

        return shown is null ? null : (Result<WorkflowView>)shown;
    }

    private static bool Takes(WorkflowPayloadReadsView reads) => reads.Whole || reads.Names is { Count: > 0 };

    private async Task OfferCards(RunInputViewModel form, Uri url, CancellationToken cancellationToken)
    {
        form.Offer([], Labels.WfRunInputReadingCards);
        var listed = await Api.ListBoards(url, cancellationToken).ConfigureAwait(true);
        if (listed.IsError)
        {
            form.Offer([], listed.Error.Message);
            return;
        }

        var cards = new List<RunCardChoice>();
        foreach (var board in listed.Value.Boards ?? [])
        {
            var read = await Api.GetBoard(url, board.Id, cancellationToken).ConfigureAwait(true);
            if (read.IsError)
            {
                form.Offer(cards, read.Error.Message);
                return;
            }

            cards.AddRange((read.Value.Board?.Cards ?? []).Select(c => new RunCardChoice(c.Card.Id, Labels.WfRunInputCard(c.Card.Title, c.Card.IssueKey, board.Name))));
        }

        form.Offer(cards, cards.Count == 0 ? Labels.WfRunInputNoCards : string.Empty);
    }
}
