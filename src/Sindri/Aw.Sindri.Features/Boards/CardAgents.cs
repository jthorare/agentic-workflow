using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.Boards;

/// <summary>Which agent a card gets for a new conversation (issues 6916 and 7468): the one a person chose, else the live profile's workflow.agent.target, else Claude Code.</summary>
internal static class CardAgents
{
    internal const string Claude = "claude-code";

    internal const string Codex = "codex";

    private const string Antigravity = "antigravity";

    /// <summary>The agents that can run a column's skill (issue 6782).</summary>
    internal static IReadOnlyList<string> WithSkills { get; } = [Claude, Codex, Antigravity];

    /// <summary>The agent a new card starts with when nothing was chosen for it: the live profile's 'workflow.agent.target', else Claude Code. Fails closed on an invalid profile unless <paramref name="forRead"/> is set (#3435).</summary>
    internal static async ValueTask<Result<string>> Default(IApprovedProfile profile, CancellationToken cancellationToken, bool forRead = false)
    {
        var loaded = forRead
            ? await profile.ForRead(cancellationToken).ConfigureAwait(false)
            : await profile.Latest(cancellationToken).ConfigureAwait(false);
        return loaded.IsError ? loaded.Error : loaded.Value?.Profile.Workflow?.Agent?.Target?.Value ?? Claude;
    }

    /// <summary>Which agent <paramref name="card"/> gets for a new conversation: the card's own choice, else <see cref="Default"/>.</summary>
    internal static ValueTask<Result<string>> Of(BoardCardRow card, IApprovedProfile profile, CancellationToken cancellationToken, bool forRead = false) =>
        card.Agent is { } chosen ? ValueTask.FromResult(Results.Success(chosen)) : Default(profile, cancellationToken, forRead);

    /// <summary>The card's running agent, else its last one; never a workflow step's. A start that failed is none: it had no conversation, so the next start is another's.</summary>
    internal static LaunchRow? Last(IReadOnlyList<LaunchRow> launches, BoardCardDetail card) =>
        CardSessionLinks.Follow(launches, CardSessionLinks.Of(card)).Where(static l => string.IsNullOrEmpty(l.Step.Run) && l.State != LaunchState.Failed)
            .OrderByDescending(static l => l.Live).ThenByDescending(static l => l.Sequence).FirstOrDefault();

    /// <summary>
    /// Whether the agent gets messages only in its terminal (issue 6916): another agent than Claude Code that reports no turn end may sit at a question, and the
    /// Enter after a message would answer it. Claude Code keeps the rule of 'has started' (issue 6774), also one that ran before an update.
    /// </summary>
    /// <param name="reportsTurnEnds">Whether the launch reports the end of a turn.</param>
    /// <param name="agent">The launch's agent, or null when no launch is known.</param>
    internal static bool OnlyInTerminal(bool reportsTurnEnds, string? agent) => !reportsTurnEnds && agent is not null && !string.Equals(agent, Claude, StringComparison.Ordinal);

    // Codex can load the user's Sindri hooks without a per-launch settings file. Require evidence from this launch.
    internal static bool ReportsTurns(ILaunchSignals files, LaunchId launch, string? provider) =>
        files.ReportsTurnEnds(launch) || (string.Equals(provider, Codex, StringComparison.Ordinal)
            && (files.PromptedAt(launch) is not null || files.HadTurn(launch)));

    internal static bool CanReadPrompt(string provider) =>
        string.Equals(provider, Codex, StringComparison.Ordinal) || string.Equals(provider, Antigravity, StringComparison.Ordinal);

    /// <summary>
    /// Whether an ended conversation of the agent comes back without a person's press (issue 6916). Only Claude Code: another agent reports no turn end yet,
    /// and the id it saved can miss, so a message, a red check, a timer or an agent's wake is kept and starts nothing.
    /// </summary>
    internal static bool ComesBackUnasked(string agent) => string.Equals(agent, Claude, StringComparison.Ordinal);

    /// <summary>What holds back an agent that does not come back unasked.</summary>
    internal static CardResumeHold OnlyByPress(string agent)
    {
        var note = $"This {Name(agent)} agent has ended. It comes back only when you press Resume or Start. Sindri types nothing into it, so write your message in its terminal then, or take the message back.";
        return new CardResumeHold(SindriErrors.WakeAgentUnreachable.With(note), note);
    }

    /// <summary>What brings the agent back once the person has put right what stopped it.</summary>
    internal static string Then(string agent) => ComesBackUnasked(agent) ? "the agent comes back by itself" : "press Resume again";

    /// <summary>A skill's name in the form that runs it as the start of a message.</summary>
    /// <remarks>Codex names a skill with '$', and '/' is for its own commands. Claude Code and Antigravity run '/name'. A run_skill step uses the same forms.</remarks>
    internal static string Typed(string agent, string skill) => (string.Equals(agent, Codex, StringComparison.Ordinal) ? "$" : "/") + skill;

    // Only a card's own live Codex can take a column skill on prompt evidence alone.
    internal static bool CanInspectForSkill(LaunchRow? row) =>
        row is { Live: true } && string.Equals(row.Target.Value, Codex, StringComparison.Ordinal) && string.IsNullOrEmpty(row.Step.Run);

    /// <summary>Whether the agent holding the card would leave a column skill waiting forever.</summary>
    internal static bool WaitsInTerminal(LaunchRow? last, string agent, ILaunchSignals files) =>
        last is not null && (last.Live || last.ResumableId is not null || last.State == LaunchState.Requested)
        && !CanInspectForSkill(last) && OnlyInTerminal(ReportsTurns(files, last.Id, agent), agent);

    /// <summary>Whether a kept line of a column has the form of <paramref name="agent"/>.</summary>
    internal static bool Runs(string agent, string line) =>
        WithSkills.Contains(agent, StringComparer.Ordinal) && line.StartsWith(Typed(agent, string.Empty), StringComparison.Ordinal);

    internal static string Name(string agent) => agent switch
    {
        Claude => "Claude Code",
        Codex => "Codex",
        "cursor" => "Cursor",
        Antigravity => "Antigravity",
        _ => agent,
    };
}
