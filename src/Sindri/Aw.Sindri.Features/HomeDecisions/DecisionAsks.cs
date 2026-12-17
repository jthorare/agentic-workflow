using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeReads;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>
/// Reads what a person needs to settle a decision (issue 5251) from where it lives: a workflow question whole from its ledger event, found by the version the needs-you view holds, its run's work item, and the
/// board card with its version. Another source has only what its Home row says. Every text is scrubbed and cleaned; nothing is stored.
/// </summary>
/// <param name="views">The needs-you rows, items, board cards and worktrees.</param>
/// <param name="ledger">The questions and clarifications.</param>
/// <param name="runs">The runs, for the work item.</param>
/// <param name="events">Reads a payload.</param>
/// <param name="scrubber">Scrubs every text that came from outside.</param>
/// <param name="clock">Whether a question's deadline passed.</param>
internal sealed class DecisionAsks(IViewReader views, ILedgerReader ledger, IWorkflowRunStore runs, EventFactory events, ITextScrubber scrubber, TimeProvider clock) : IHomeAskReader
{
    private const int BlockChars = 4000;
    private const int LineChars = 500;

    public async ValueTask<Result<HomeAsk?>> Read(HomeRow row, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Decision is null)
        {
            return Results.Success<HomeAsk?>(value: null);
        }

        var snapshot = await Snapshot(row, row.Decision, cancellationToken).ConfigureAwait(false);
        return snapshot.IsError ? snapshot.Error : snapshot.Value.Ask;
    }

    /// <summary>The decision as it is now, for an act.</summary>
    /// <param name="row">The decision's row.</param>
    /// <param name="decision">The row's decision record.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The snapshot, or a failed read's error.</returns>
    internal async ValueTask<Result<DecisionSnapshot>> Snapshot(HomeRow row, HomeDecision decision, CancellationToken cancellationToken)
    {
        var question = await Question(decision, cancellationToken).ConfigureAwait(false);
        if (question.IsError)
        {
            return question.Error;
        }

        var card = await Card(decision, cancellationToken).ConfigureAwait(false);
        if (card.IsError)
        {
            return card.Error;
        }

        var version = question.Value?.Sequence.ToString(CultureInfo.InvariantCulture) ?? decision.Facts.Version ?? string.Empty;
        var clarified = await Clarified(row, version, cancellationToken).ConfigureAwait(false);
        if (clarified.IsError)
        {
            return clarified.Error;
        }

        var target = await Target(decision, question.Value, card.Value, cancellationToken).ConfigureAwait(false);
        if (target.IsError)
        {
            return target.Error;
        }

        var closed = Closed(row, decision, question.Value);
        var said = Said(row, question.Value?.Payload) with
        {
            Target = target.Value,
            CannotAnswer = closed ?? Unanswerable(decision, question.Value),
            Clarification = clarified.Value,
        };
        var ask = said with { Expect = new HomeAskExpect(version, Evidence(said, decision.Facts.Head), card.Value is { } held ? string.Create(CultureInfo.InvariantCulture, $"{held.Id.Value}@v{held.Version}") : null) };
        return new DecisionSnapshot(ask with { Effects = AskEffects.Of(ask, closed is null) }, question.Value, closed);
    }

    // The decision's workflow question: its live row gives the version, the ledger its words. A question the view dropped is read at the version Home last saw.
    private async ValueTask<Result<AskedQuestion?>> Question(HomeDecision decision, CancellationToken cancellationToken)
    {
        var surface = decision.Surfaces.FirstOrDefault(static s => string.Equals(s.Source, WorkflowQuestionSource.SourceName, StringComparison.Ordinal));
        if (surface is null || QuestionRef.Of(surface.Ref) is not { } asks)
        {
            return Results.Success<AskedQuestion?>(value: null);
        }

        var live = await views.Get<NeedsYouRowRecord>(ViewNames.NeedsYou, surface.Ref, cancellationToken).ConfigureAwait(false);
        if (live.IsError)
        {
            return live.Error;
        }

        var sequence = live.Value?.Sequence ?? (long.TryParse(decision.Facts.Version, NumberStyles.None, CultureInfo.InvariantCulture, out var seen) ? seen : 0);
        if (sequence < 1)
        {
            return new AskedQuestion(asks, sequence, Payload: null, Open: false);
        }

        var recorded = await ledger.ReadAfter(sequence - 1, 1, cancellationToken).ConfigureAwait(false);
        if (recorded.IsError)
        {
            return recorded.Error;
        }

        var found = recorded.Value.FirstOrDefault(e => e.Sequence == sequence && string.Equals(e.Envelope.Type, EventTypes.WorkflowQuestion, StringComparison.Ordinal));
        var payload = found is null ? null : events.Payload<WorkflowQuestionPayload>(found);
        return payload is { IsError: true } ? payload.Error : new AskedQuestion(asks, sequence, payload?.Value, live.Value is not null);
    }

    private async ValueTask<Result<BoardCardRow?>> Card(HomeDecision decision, CancellationToken cancellationToken) =>
        decision.Card is { } card
            ? await views.Get<BoardCardRow>(ViewNames.BoardCards, card.Value[(card.Value.IndexOf(':', StringComparison.Ordinal) + 1)..], cancellationToken).ConfigureAwait(false)
            : Results.Success<BoardCardRow?>(value: null);

    private async ValueTask<Result<HomeClarification?>> Clarified(HomeRow row, string version, CancellationToken cancellationToken)
    {
        var last = await ledger.LatestByKeyPrefix(DecisionMarks.ClarifiedKey(row.Id), cancellationToken).ConfigureAwait(false);
        if (last.IsError || last.Value is null)
        {
            return last.IsError ? last.Error : Results.Success<HomeClarification?>(value: null);
        }

        var payload = events.Payload<HomeDecisionClarified>(last.Value);
        if (payload.IsError)
        {
            return payload.Error;
        }

        // why: a clarification belongs to the question it was asked about, not to the next one
        return string.Equals(payload.Value.Ask, version, StringComparison.Ordinal)
            ? new HomeClarification(payload.Value.Text, payload.Value.By, payload.Value.At)
            : Results.Success<HomeClarification?>(value: null);
    }

    private async ValueTask<Result<HomeAskTarget>> Target(HomeDecision decision, AskedQuestion? question, BoardCardRow? card, CancellationToken cancellationToken)
    {
        var branch = card is null ? Results.Success<string?>(value: null) : await Branch(card, cancellationToken).ConfigureAwait(false);
        if (branch.IsError)
        {
            return branch.Error;
        }

        var surface = decision.Surfaces.FirstOrDefault(static s => string.Equals(s.Source, WorkflowQuestionSource.SourceName, StringComparison.Ordinal)) ?? decision.Surfaces.FirstOrDefault();
        var item = question is null ? null : await RunItem.Of(runs, views, question.Ref.Run, cancellationToken).ConfigureAwait(false);
        return new HomeAskTarget(
            surface?.Source ?? HomeDecisionReconcile.SourceName,
            surface?.Ref ?? decision.Key,
            question?.Ref.Run,
            question?.Ref.Workflow,
            question?.Ref.Node,
            question?.Ref.Item,
            item is null ? null : item.Alias?.Value ?? item.Id.Value,
            branch.Value,
            card?.Id.Value,
            card is null ? null : Line(card.Title));
    }

    // The branch of the card's one worktree; with several, none is the exact one.
    private async ValueTask<Result<string?>> Branch(BoardCardRow card, CancellationToken cancellationToken)
    {
        var trees = await views.List<WorktreeRow>(ViewNames.Worktrees, cancellationToken).ConfigureAwait(false);
        if (trees.IsError)
        {
            return trees.Error;
        }

        var branches = trees.Value.Where(t => t.Card == card.Id).Select(static t => t.Branch).Distinct(StringComparer.Ordinal).Take(2).ToList();
        return branches.Count == 1 ? branches[0] : (string?)null;
    }

    // What the source says, cleaned; the target, versions and effects are filled in by the caller.
    private HomeAsk Said(HomeRow row, WorkflowQuestionPayload? asked)
    {
        var options = asked?.Choices.Select(Line).ToList() ?? [];
        return new HomeAsk(
            asked is null ? row.Title : Block(asked.Question),
            asked?.Observed is { } observed ? Block(observed) : null,
            options,
            TakesText: asked is not null && options.Count == 0,
            asked?.Recommended is { } recommended ? Line(recommended) : null,
            asked?.Tradeoff is { } tradeoff ? Block(tradeoff) : null,
            asked?.Proof?.Select(Line).ToList() ?? [],
            asked is null ? null : NeedsYouRoutes.WorkflowRun(asked.Run),
            asked?.Default is { } fallback ? Line(fallback) : null,
            asked?.TimeoutAt,
            new HomeAskTarget(string.Empty, string.Empty),
            Effects: [],
            new HomeAskExpect(string.Empty, string.Empty, Card: null),
            CannotAnswer: null);
    }

    private string? Closed(HomeRow row, HomeDecision decision, AskedQuestion? question)
    {
        if (row.State == HomeState.Done || decision.AnsweredOn is not null)
        {
            return "The decision is already answered.";
        }

        if (question is { Open: false })
        {
            return "The question is already answered, or its run moved on.";
        }

        return question?.Payload?.TimeoutAt is { } until && until <= clock.GetUtcNow()
            ? string.Create(CultureInfo.InvariantCulture, $"The question stopped waiting at {until:u}.")
            : null;
    }

    private static string? Unanswerable(HomeDecision decision, AskedQuestion? question)
    {
        if (question is not null)
        {
            return question.Payload is null ? "Sindri can't find the question's text (fix: answer it from its run)." : null;
        }

        var surface = decision.Surfaces.FirstOrDefault();
        return string.Equals(surface?.Source, MetaOwnerQueueSource.SourceName, StringComparison.Ordinal)
            ? $"Sindri can't answer an aw-meta question yet (fix: aw-meta owner-answer {surface?.Ref} --answer \"<text>\")."
            : "Sindri can't answer this decision yet (fix: answer it where it was asked).";
    }

    // why: each list says its length first, so a text that moves from one field to the next is another digest
    private static string Evidence(HomeAsk ask, string? head)
    {
        string[] parts =
        [
            ask.Decision, ask.Observed ?? string.Empty, ask.Recommended ?? string.Empty, ask.Tradeoff ?? string.Empty, head ?? string.Empty,
            ask.Options.Count.ToString(CultureInfo.InvariantCulture), .. ask.Options,
            ask.Proof.Count.ToString(CultureInfo.InvariantCulture), .. ask.Proof,
        ];
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001f', parts))))[..16];
    }

    private string Line(string text) => SafeText.Clean(scrubber, text, LineChars);

    private string Block(string text) => SafeText.CleanBlock(scrubber, text, BlockChars);
}
