using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The card side of 'open_draft_pr' (issue 6750): after the push and the open, the card shows the pull request (<see cref="CardPullShown"/>). A run that a column binding started only links: the
/// binding's own rule decides where its card goes (issue 5567).
/// </summary>
/// <param name="pulls">Pushes and opens.</param>
/// <param name="runs">Reads what started the run.</param>
/// <param name="gate">The card's lock and the hands-off check.</param>
/// <param name="shown">Puts it on the card.</param>
/// <param name="log">Says what a card did not get.</param>
internal sealed partial class CardDraftPull(IDraftPullPort pulls, IWorkflowRunStore runs, ICardAutomationGate gate, CardPullShown shown, ILogger<CardDraftPull> log) : IDraftPullPort
{
    public async ValueTask<Result<DraftPullMade>> Publish(DraftPullAsk ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        var made = await pulls.Publish(ask, cancellationToken).ConfigureAwait(false);
        if (made.IsError)
        {
            return made;
        }

        // why best effort: the pull request is open already, so a card that refuses (hands-off, removed, held by other work) is no reason to fail the step
        try
        {
            var run = await runs.Get(ask.Run, cancellationToken).ConfigureAwait(false);
            var bound = run is { IsSuccess: true, Value: { } started } && BoardRunTrigger.Parse(started.Trigger) is not null;
            var pull = new CardPull(NameOf(made.Value), Draft: true, CardPull.OfRun + ask.Run.Value) { Run = ask.Run, Moves = !bound };
            var done = run.IsError ? run.Error : await gate.Automated(ask.Card, (card, ct) => shown.Show(card, pull, ct), cancellationToken).ConfigureAwait(false);
            if (done.IsError)
            {
                Refused(log, ask.Card.Value, made.Value.Link, done.Error.Code);
            }
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)   // boundary: as above
        {
            Failed(log, e, ask.Card.Value, made.Value.Link);
        }

        return made;
    }

    // 'https://host/owner/name/pull/7' is 'owner/name#7'
    private static string NameOf(DraftPullMade made)
    {
        var path = new Uri(made.Link).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return BoardPr.Format(path[0] + "/" + path[1], made.Number);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The card {Card} did not get the pull request {Link} ({Code})")]
    private static partial void Refused(ILogger logger, string card, string link, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Showing the pull request {Link} on the card {Card} failed")]
    private static partial void Failed(ILogger logger, Exception error, string card, string link);
}
