using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.TerminalDelivery;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Finds the one place a card's reply goes, from trusted records: first the question the card's run is waiting on, else the terminal of a live launch
/// (<see cref="Pick"/> says which). Never a new session.
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class CardReplyTargets(IBoardViewReader views, IWorkflowRunStore runs, ILedgerReader ledger,
    EventFactory events, ICardReplyTerminal terminal, ILaunchSignals files, CardRunIndex? cardRuns = null)
{
    internal const string QuestionRoute = "question";
    internal const string TerminalRoute = "terminal";

    internal async ValueTask<Result<CardReplyTarget>> Resolve(
        BoardCardDetail detail, bool automatic, CancellationToken cancellationToken, bool checkInput = true)
    {
        if (detail.Card.HandsOff || detail.Card.Archived)
        {
            return Unavailable(detail.Card.HandsOff ? "The card is hands-off." : "The card is archived.");
        }

        var listed = cardRuns is null ? await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false) : await cardRuns.Read(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var run = LiveRun(listed.Value, detail.Card.Id);
        if (run is not null)
        {
            var asked = await Questions(run, cancellationToken).ConfigureAwait(false);
            if (asked.IsError)
            {
                return asked.Error;
            }

            if (asked.Value.Count > 0)
            {
                return asked.Value.Count == 1 ? asked.Value[0] : Unavailable("The run asks more than one question; answer each from the run.");
            }
        }

        return await Terminal(detail, run, automatic, checkInput, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Who a column's line may reach (issue 6782): the card's own agent, never a workflow step's. While a run of the card is open its step agents
    /// have the seat, and the line waits.
    /// </summary>
    internal async ValueTask<Result<(bool RunOpen, LaunchId? Launch)>> Own(BoardCardDetail detail, CancellationToken cancellationToken)
    {
        var index = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (index.IsError || listed.IsError)
        {
            return index.IsError ? index.Error : listed.Error;
        }

        if (LiveRun(index.Value, detail.Card.Id) is not null)
        {
            return (true, null);
        }

        var own = listed.Value.Where(static l => string.IsNullOrEmpty(l.Step.Run)).ToList();
        return (false, Pick(own, run: null, detail.History, automatic: true)?.Id);
    }

    /// <summary>Whether a launch is over: its session ran and ended, or it was refused.</summary>
    internal async ValueTask<Result<bool>> Over(string launch, CancellationToken cancellationToken)
    {
        var row = await views.Get<LaunchRow>(ViewNames.Launches, launch, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : row.Value is { State: LaunchState.Failed } or { StartedProcess: true, Live: false };
    }

    /// <summary>Whether the agent in the launch's terminal is known to have ended, also before its end is recorded.</summary>
    internal async ValueTask<bool> Ended(LaunchId launch, CancellationToken cancellationToken) =>
        await terminal.Input(launch, cancellationToken).ConfigureAwait(false) == TerminalInput.Ended;

    /// <summary><see cref="CardAgents.OnlyInTerminal"/> for a launch.</summary>
    internal async ValueTask<Result<bool>> TerminalOnly(
        LaunchId launch, CancellationToken cancellationToken, bool sending = false, bool columnSkill = false)
    {
        var row = await views.Get<LaunchRow>(ViewNames.Launches, launch.Value, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        var provider = row.Value?.Target.Value;
        var inspectSkill = columnSkill && CardAgents.CanInspectForSkill(row.Value);
        // A direct reply can skip the queue. Never type into a Codex with only user-installed hooks
        // without checking its prompt, even if an earlier turn left a stop marker.
        if (sending && string.Equals(provider, CardAgents.Codex, StringComparison.Ordinal) && !files.ReportsTurnEnds(launch))
        {
            return (!inspectSkill && !CardAgents.ReportsTurns(files, launch, provider))
                || await IdleTurn(launch, row.Value, cancellationToken).ConfigureAwait(false) is null;
        }

        return !inspectSkill && CardAgents.OnlyInTerminal(CardAgents.ReportsTurns(files, launch, provider), provider);
    }

    // The prompt hook can run without the matching Stop. Use a stable key for that turn so successive
    // delivery passes cannot each spend the same idle observation on another message.
    internal async ValueTask<DateTimeOffset?> IdleTurn(LaunchId launch, LaunchRow? row, CancellationToken cancellationToken)
    {
        var ended = CardAgentTurns.End(files, launch);
        if (ended is not null && (files.ReportsTurnEnds(launch) || row is not { Target.Value: CardAgents.Codex }))
        {
            return ended;
        }

        return await AtPrompt(launch, row, ended, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<DateTimeOffset?> AtPrompt(LaunchId launch, LaunchRow? row, DateTimeOffset? ended, CancellationToken cancellationToken)
    {
        if (row is not { Live: true } || !CardAgents.CanReadPrompt(row.Target.Value) || !CanInspect(launch))
        {
            return null;
        }

        var prompted = files.PromptedAt(launch);
        var idle = await terminal.HasIdlePrompt(launch, row.Target, cancellationToken).ConfigureAwait(false);
        return idle && CanInspect(launch) && files.PromptedAt(launch) == prompted ? ended ?? prompted ?? row.RequestedAt : null;
    }

    internal async ValueTask<bool> EmptyAfterSend(LaunchId launch, LaunchRow? row, DateTimeOffset turn, CancellationToken cancellationToken) =>
        row is not null && CardAgents.CanReadPrompt(row.Target.Value)
            ? await AtPrompt(launch, row, CardAgentTurns.End(files, launch), cancellationToken).ConfigureAwait(false) == turn
            : await terminal.HasEmptyBox(launch, cancellationToken).ConfigureAwait(false);

    private bool CanInspect(LaunchId launch) => files.Started(launch) && !files.TakenOver(launch) && !files.OwnerWaiting(launch)
        && !files.ToolRunning(launch) && !files.BackgroundRunning(launch);

    /// <summary>Whether the launch's agent has reported itself: Sindri types into no other (issue 6774).</summary>
    internal bool Started(LaunchId launch) => files.Started(launch);

    internal async ValueTask<bool> Takes(LaunchId launch, CancellationToken cancellationToken) =>
        await terminal.Input(launch, cancellationToken).ConfigureAwait(false) == TerminalInput.Ready;

    /// <summary>Whether an agent of the card is running: the live launch of its open run, or a live launch linked to it. Its terminal may still take no input.</summary>
    internal async ValueTask<Result<bool>> HasAgent(BoardCardDetail detail, CancellationToken cancellationToken)
    {
        var agent = await Agent(detail, cancellationToken).ConfigureAwait(false);
        return agent.IsError ? agent.Error : agent.Value is not null;
    }

    /// <summary>The launch of the card's running agent as a person's reply sees it, or null when none runs. Its terminal may still take no input.</summary>
    internal async ValueTask<Result<LaunchId?>> Agent(BoardCardDetail detail, CancellationToken cancellationToken)
    {
        var listed = cardRuns is null ? await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false) : await cardRuns.Read(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var launch = await Launch(detail, LiveRun(listed.Value, detail.Card.Id), automatic: false, cancellationToken).ConfigureAwait(false);
        if (launch.IsError)
        {
            return launch.Error;
        }

        return launch.Value?.Id;
    }

    /// <summary>
    /// The token of a reply that can wait for a stopped agent of the card, or null: the newest ended Claude Code launch linked to the card that can be
    /// resumed, and only while no agent of the card runs.
    /// </summary>
    internal async ValueTask<Result<(LaunchId Launch, string Token)?>> Waitable(BoardCardDetail detail, CancellationToken cancellationToken)
    {
        var none = Results.Success<(LaunchId, string)?>(value: null);
        if (detail.Card.HandsOff || detail.Card.Archived)
        {
            return none;
        }

        var running = await HasAgent(detail, cancellationToken).ConfigureAwait(false);
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (running.IsError || listed.IsError)
        {
            return running.IsError ? running.Error : listed.Error;
        }

        var sessions = Sessions(detail);
        var last = running.Value ? null : listed.Value
            .Where(l => CanComeBack(l, sessions))
            .OrderByDescending(static l => l.Sequence).FirstOrDefault();
        return last is null ? none : (last.Id, Token("wait", "launch:" + last.Id.Value, 0));
    }

    internal static IEnumerable<string> Ids(IEnumerable<LaunchRow> launches) =>
        launches.SelectMany(static l => new[] { l.SessionId?.Value, l.ReportedSessionId?.Value }).OfType<string>();

    // why: a session without the turn hooks, resumed, never reports a turn end, so a message would wait for it for ever
    private bool CanComeBack(LaunchRow launch, HashSet<string> sessions) =>
        launch.Resumable && string.Equals(launch.Target.Value, "claude-code", StringComparison.Ordinal) && Of(launch, sessions) && files.ReportsTurnEnds(launch.Id);

    private static HashSet<string> Sessions(BoardCardDetail detail) =>
        detail.Links.Where(static l => string.Equals(l.Kind, nameof(BoardCardLinkKind.Session), StringComparison.OrdinalIgnoreCase))
            .Select(static l => l.Reference[(l.Reference.LastIndexOfAny(['/', ':']) + 1)..]).ToHashSet(StringComparer.Ordinal);

    private static bool Of(LaunchRow launch, HashSet<string> sessions) =>
        sessions.Contains(LaunchSessionName.For(launch.Id))
        || (launch.SessionId is { } known && sessions.Contains(known.Value))
        || (launch.ReportedSessionId is { } reported && sessions.Contains(reported.Value));

    // the card's runs come from the index, which holds no test run
    private static WorkflowRunRow? LiveRun(CardRunLookup runs, BoardCardId card) =>
        runs.Of(card.Value).Where(static r => IsOpen(r.Status))
            .OrderByDescending(static r => r.StartedAt).ThenByDescending(static r => r.Sequence)
            .FirstOrDefault();

    internal static bool IsOpen(string status) =>
        string.Equals(status, RunWords.Of(WorkflowRunStatus.Running), StringComparison.Ordinal) || string.Equals(status, RunWords.Of(WorkflowRunStatus.Waiting), StringComparison.Ordinal);

    private async ValueTask<Result<LaunchRow?>> Launch(BoardCardDetail detail, WorkflowRunRow? run, bool automatic, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var index = cardRuns is null ? await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false) : await cardRuns.Read(views, cancellationToken).ConfigureAwait(false);
        if (index.IsError)
        {
            return index.Error;
        }

        // why: the step agent of an agent's own run is never the card's agent
        var triggers = index.Value.Of(detail.Card.Id.Value).ToDictionary(static r => r.Id.Value, static r => r.Trigger, StringComparer.Ordinal);
        var cards = listed.Value.Where(l => !CardToolRuns.Is(l.Step.Run, triggers.GetValueOrDefault, listed.Value)).ToList();
        return Pick(cards, run?.Id.Value, detail.History, automatic);
    }

    private async ValueTask<Result<CardReplyTarget>> Terminal(
        BoardCardDetail detail, WorkflowRunRow? run, bool automatic, bool checkInput, CancellationToken cancellationToken)
    {
        var found = await Launch(detail, run, automatic, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { } launch)
        {
            return Unavailable(detail.Links.Any(IsSession)
                ? "No agent that Sindri can type into is running for this card. If its linked session runs (for example one from 'sindri agents start'), write in its terminal."
                : "No agent of this card is running.");
        }

        if (checkInput && await terminal.Input(launch.Id, cancellationToken).ConfigureAwait(false) is var input and not TerminalInput.Ready)
        {
            return Unavailable(TerminalInputWords.Of(input, launch.Attach));
        }

        var canonical = "launch:" + launch.Id.Value;
        return new CardReplyTarget(TerminalRoute, canonical, Token(TerminalRoute, canonical, 0), launch.Id.Value) { Terminal = launch.Id, Agent = Named(launch), Provider = launch.Target.Value };
    }

    // why: the words of the card's session link, so a person matches the reply's agent to a line of the card (issue 6393); a step's agent also names its run
    private static string Named(LaunchRow launch) =>
        $"{launch.Target.Value}/{LaunchSessionName.For(launch.Id)}{(launch.Step.Run is { } run ? $" (run {run}{(launch.Step.Node is { } node ? ", step " + node : string.Empty)})" : string.Empty)}";

    private static bool IsSession(BoardCardLinkView link) => string.Equals(link.Kind, nameof(BoardCardLinkKind.Session), StringComparison.OrdinalIgnoreCase);

    private static Error Unavailable(string reason) => SindriErrors.InvalidInput.With(reason);

    private static string Token(string route, string canonical, long sequence) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{route}|{canonical}|{sequence}"))));
}
