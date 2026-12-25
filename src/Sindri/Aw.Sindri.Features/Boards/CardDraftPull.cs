#pragma warning disable CS9113, MA0182, IDE0005 // red stub
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>The card side of 'open_draft_pr' (issue 6750): the card of the pull request shows it and moves to 'Drafts', or says why it stays.</summary>
internal sealed class CardDraftPull(IDraftPullPort pulls, BoardBindings store, IWorkflowRunStore runs, ICardAutomationGate gate, IBoardCards cards, TimeProvider time, ILogger<CardDraftPull> log) : IDraftPullPort
{
    public ValueTask<Result<DraftPullMade>> Publish(DraftPullAsk ask, CancellationToken cancellationToken) => throw new NotSupportedException();
}
