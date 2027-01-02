using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>One red pull request a 'board_card_wake' node asks about.</summary>
/// <param name="Run">The run the node belongs to.</param>
/// <param name="Node">The node; an earlier run's answer for the same commit is read from its row.</param>
/// <param name="Pr">The pull request, as <see cref="CardContracts.BoardPr"/> writes it ('owner/repo#42').</param>
/// <param name="HeadSha">The commit its checks ran on.</param>
public sealed record BoardWakeAsk(WorkflowRunId Run, NodeId Node, string Pr, string HeadSha)
{
    /// <summary>True when the pull request conflicts with its base; false for red checks.</summary>
    public bool Conflict { get; init; }

    /// <summary>The tip of the base branch of a conflict, so a conflict with a newer base is told again.</summary>
    public string? BaseSha { get; init; }

    /// <summary>True when the forge just said that <see cref="HeadSha"/> is the pull request's head, so a line about another head is old.</summary>
    public bool HeadSeen { get; init; }

    /// <summary>True when a new comment on the pull request is what asks.</summary>
    public bool Comment { get; init; }

    /// <summary>True when the board's proof command says that the change at <see cref="HeadSha"/> failed its proof.</summary>
    public bool ProofFailed { get; init; }

    /// <summary>True when red checks are what asks.</summary>
    public bool RedChecks => !Conflict && !Comment && !ProofFailed;

    /// <summary>The key of a comment's message, so two comments are two messages and one comment is one.</summary>
    public string CommentKey { get; init; } = string.Empty;

    /// <summary>The login whose comment asks; the agent acts on that login's comments only.</summary>
    public string Commenter { get; init; } = string.Empty;

    /// <summary>One message per card and key.</summary>
    public string EventKey => Comment ? CommentKey : Conflict ? $"conflict:{HeadSha}:{BaseSha}" : ProofFailed ? "proof-failed:" + HeadSha : "checks:" + HeadSha;
}
