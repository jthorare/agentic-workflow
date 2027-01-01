using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>One resolved destination: the question a run of the card asks, or the terminal of the card's live launch.</summary>
internal sealed record CardReplyTarget(string Route, string Canonical, string Token, string Launch)
{
    internal LaunchId? Terminal { get; init; }

    /// <summary>The agent that gets the reply, as the card's session link names it; null for a question a workflow asks (issue 6393).</summary>
    internal string? Agent { get; init; }

    /// <summary>The agent provider of <see cref="Terminal"/> (e.g. 'claude-code', 'antigravity', 'codex'), or null.</summary>
    internal string? Provider { get; init; }

    /// <summary>True for a question an agent session asked: the answer is typed into that session (issue 5956).</summary>
    internal bool AskedInTerminal { get; init; }

    internal GraphAnswer? Answer { get; init; }

    internal long QuestionSequence { get; init; }

    internal string? Question { get; init; }

    /// <summary>The run that asks, or null for a terminal.</summary>
    internal string? Run => Answer?.Run.Value;

    /// <summary>The step that asks, or null for a terminal.</summary>
    internal string? Node => Answer?.Node.Value;

    internal IReadOnlyList<string> Choices { get; init; } = [];

    internal bool FreeText { get; init; }

    internal string? Observed { get; init; }

    internal string? Recommended { get; init; }
}
