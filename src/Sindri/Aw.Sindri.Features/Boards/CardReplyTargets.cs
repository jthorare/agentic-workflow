using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Finds the one place a card's reply goes, from trusted records: first the question the card's run is waiting on, else the terminal of the run's live launch,
/// else the terminal of a live launch linked to the card. Never a new session.
/// </summary>
internal sealed class CardReplyTargets(IViewReader views, IWorkflowRunStore runs, ILedgerReader ledger, EventFactory events, ICardReplyTerminal terminal)
{
    internal const string QuestionRoute = "question";
    internal const string TerminalRoute = "terminal";

    internal async ValueTask<Result<CardReplyTarget>> Resolve(BoardCardDetail detail, CancellationToken cancellationToken)
    {
        if (detail.Card.HandsOff || detail.Card.Archived)
        {
            return Unavailable(detail.Card.HandsOff ? "The card is hands-off." : "The card is archived.");
        }

        var listed = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var run = OpenRun(listed.Value, detail);
        var asked = run is null ? null : await Asked(run, cancellationToken).ConfigureAwait(false);
        return asked ?? await Terminal(detail, run, cancellationToken).ConfigureAwait(false);
    }

    // the card's newest run that still runs or waits; a test run never takes a reply
    private static WorkflowRunRow? OpenRun(IEnumerable<WorkflowRunRow> runs, BoardCardDetail detail) =>
        runs.Where(r => !string.Equals(r.Mode, WorkflowRunMode.Test, StringComparison.Ordinal) && CardBoundRun.CardOf(r.Trigger) == detail.Card.Id && Open(r.Status))
            .OrderByDescending(static r => r.StartedAt).ThenByDescending(static r => r.Sequence)
            .FirstOrDefault();

    private static bool Open(string status) =>
        string.Equals(status, RunWords.Of(WorkflowRunStatus.Running), StringComparison.Ordinal)
            || string.Equals(status, RunWords.Of(WorkflowRunStatus.Waiting), StringComparison.Ordinal);

    // the run's one open question, or why it can't be read or picked; null when it asks nothing
    private async ValueTask<Result<CardReplyTarget>?> Asked(WorkflowRunRow run, CancellationToken cancellationToken)
    {
        var asked = await Questions(run, cancellationToken).ConfigureAwait(false);
        if (asked.IsError)
        {
            return asked.Error;
        }

        if (asked.Value.Count > 1)
        {
            return Unavailable("The run asks more than one question; answer each from the run.");
        }

        return asked.Value.Count == 1 ? (Result<CardReplyTarget>)asked.Value[0] : null;
    }

    private async ValueTask<Result<IReadOnlyList<CardReplyTarget>>> Questions(WorkflowRunRow run, CancellationToken cancellationToken)
    {
        var nodes = await runs.NodeRuns(run.Id, cancellationToken).ConfigureAwait(false);
        if (nodes.IsError)
        {
            return nodes.Error;
        }

        var found = new List<CardReplyTarget>();
        foreach (var node in nodes.Value.Where(static n => n.Status == NodeRunStatus.Waiting))
        {
            var answer = new GraphAnswer(run.Id, node.NodeId, Text: null, Choice: null, By: string.Empty) { Item = node.ItemIndex > 0 ? node.ItemIndex : null };
            var asked = await ledger.ByKey(QuestionAsks.Key(EventTypes.WorkflowQuestion, answer), cancellationToken).ConfigureAwait(false);
            var answered = await ledger.ByKey(QuestionAsks.Key(EventTypes.WorkflowAnswered, answer), cancellationToken).ConfigureAwait(false);
            if (asked.IsError || answered.IsError)
            {
                return asked.IsError ? asked.Error : answered.Error;
            }

            if (asked.Value is null || answered.Value is not null)
            {
                continue;
            }

            var payload = events.Payload<WorkflowQuestionPayload>(asked.Value);
            if (payload.IsError)
            {
                return payload.Error;
            }

            var canonical = QuestionAsks.Key("ask", answer);
            found.Add(new CardReplyTarget(QuestionRoute, canonical, Token(QuestionRoute, canonical, asked.Value.Sequence), string.Empty)
            {
                Answer = answer,
                QuestionSequence = asked.Value.Sequence,
                Question = payload.Value.Question,
                Choices = payload.Value.Choices,
            });
        }

        return Results.Success<IReadOnlyList<CardReplyTarget>>(found);
    }

    private async ValueTask<Result<CardReplyTarget>> Terminal(BoardCardDetail detail, WorkflowRunRow? run, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var sessions = detail.Links.Where(static l => string.Equals(l.Kind, nameof(BoardCardLinkKind.Session), StringComparison.OrdinalIgnoreCase))
            .Select(static l => l.Reference[(l.Reference.LastIndexOf('/') + 1)..]).ToHashSet(StringComparer.Ordinal);
        var live = listed.Value.Where(static l => l.Live).OrderByDescending(static l => l.Sequence).ToList();
        var launch = (run is null ? null : live.Find(l => string.Equals(l.Step.Run, run.Id.Value, StringComparison.Ordinal)))
            ?? live.Find(l => sessions.Contains(LaunchSessionName.For(l.Id))
                || (l.SessionId is { } known && sessions.Contains(known.Value))
                || (l.ReportedSessionId is { } reported && sessions.Contains(reported.Value)));
        if (launch is null)
        {
            return Unavailable("No agent of this card is running.");
        }

        if (!await terminal.Ready(launch.Id, cancellationToken).ConfigureAwait(false))
        {
            return Unavailable("The agent's terminal takes no input (ended, in scroll mode or not a tmux session).");
        }

        var canonical = "launch:" + launch.Id.Value;
        return new CardReplyTarget(TerminalRoute, canonical, Token(TerminalRoute, canonical, 0), launch.Id.Value) { Terminal = launch.Id };
    }

    private static Error Unavailable(string reason) => SindriErrors.InvalidInput.With(reason);

    private static string Token(string route, string canonical, long sequence) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{route}|{canonical}|{sequence}"))));
}
