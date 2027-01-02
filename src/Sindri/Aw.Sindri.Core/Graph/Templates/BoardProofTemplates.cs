using System.Text.Json;

namespace Aw.Sindri.Core.Graph.Templates;

/// <summary>The workflows that 'sindri board enable-proof-gate' puts on a board: build, review, proof gate, merge and the check before the board closes. Each is made for the board's own repo.</summary>
public static partial class BoardProofTemplates
{
    /// <summary>The stage of the workflow that proves a card.</summary>
    public const string ProofGate = "proof-gate";

    /// <summary>The stage of the workflow that merges a proven card.</summary>
    public const string Merge = "merge-proven";

    /// <summary>The stage of the workflow that checks a board before it closes.</summary>
    public const string Close = "close-proof";

    /// <summary>The title of the card whose proof shows live delivery, sprawl and performance. The close check finds the card by it.</summary>
    public const string AuditCard = "Post-Ship Perf & Sprawl Audit";

    internal const string CloseName = "stage-board-close-proof";

    internal const string CloseDescription =
        "Checks a board before you close it, without a model: every card is proven, every pull request is merged, "
        + "the post-ship audit shows live delivery, no sprawl and the speed before and after, "
        + "and the sweeps and pictures your close policy asks for are there. "
        + "Run it with a payload of boardId. Before you turn it on, put the path of your checkout in place of @board.repoPath@.";

    private const string Repo = "@board.repo@";
    private const string RepoPath = "@board.repoPath@";

    private static readonly (string Stage, bool TurnsOn, string Json)[] _sources =
    [
        ("build-proof", false, BuildJson),
        ("review-2x", false, ReviewJson),
        (ProofGate, true, DeterministicProofGate.Json),
        (Merge, true, MergeJson),
        (Close, true, CloseJson),
    ];

    /// <summary>Makes every workflow for one repo.</summary>
    /// <param name="repo">The repo's name in the profile.</param>
    /// <param name="checkout">The path of its checkout.</param>
    /// <returns>The workflows, in the order a card meets them.</returns>
    public static IReadOnlyList<BoardProofTemplate> For(string repo, string checkout)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repo);
        ArgumentException.ThrowIfNullOrWhiteSpace(checkout);
        return [.. _sources.Select(source => new BoardProofTemplate(source.Stage, source.TurnsOn, Parse(source.Stage, source.Json
            .Replace(RepoPath, Quoted(checkout), StringComparison.Ordinal)
            .Replace(Repo, Quoted(repo), StringComparison.Ordinal))))];
    }

    // why: a path may hold a quote or a backslash, and it goes into JSON text
    private static string Quoted(string text) => JsonEncodedText.Encode(text).ToString();

    private static GraphSpec Parse(string stage, string json)
    {
        // why: the JSON is ours; a parse failure is a bug in the text, not an expected error
        var parsed = GraphJson.Parse(json);
        return parsed.IsSuccess ? parsed.Value : throw new InvalidOperationException($"template '{stage}' does not parse: {parsed.Error.Message}");
    }
}
