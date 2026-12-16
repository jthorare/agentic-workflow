using System.Text.Json.Serialization;
using Aw.CodeIndex.Core.Similarity;
using Aw.CodeIndex.Core.Values;

namespace Aw.CodeIndex.Features.FindDuplicates;

/// <summary>The duplicate check's answer (issue 4928); the JSON names are the ones /review reads.</summary>
/// <param name="State">Ok, or not-indexed with nothing checked.</param>
/// <param name="Repo">The repo the checkout belongs to, or null when it is not in the scope.</param>
/// <param name="IndexCommit">The commit the index describes, or null when not indexed.</param>
/// <param name="Base">The merge base the diff starts from, or null when not indexed.</param>
/// <param name="Head">The head commit, or null when not indexed.</param>
/// <param name="Checked">How many new or rewritten symbols were compared.</param>
/// <param name="Findings">One finding per new symbol that repeats an indexed one, by path then line.</param>
/// <param name="Note">One plain line about the answer.</param>
public sealed record DuplicatesAnswer(
    [property: JsonPropertyName("state")] DuplicatesState State,
    [property: JsonPropertyName("repo")] RepoName? Repo,
    [property: JsonPropertyName("index_commit")] CommitSha? IndexCommit,
    [property: JsonPropertyName("base")] CommitSha? Base,
    [property: JsonPropertyName("head")] CommitSha? Head,
    [property: JsonPropertyName("checked")] int Checked,
    [property: JsonPropertyName("findings")] IReadOnlyList<DuplicateFinding> Findings,
    [property: JsonPropertyName("note")] string Note)
{
    /// <summary>The answer when nothing could be checked.</summary>
    /// <param name="repo">The repo, when the checkout is in the scope.</param>
    /// <param name="note">Why.</param>
    /// <returns>A not-indexed answer with no findings.</returns>
    public static DuplicatesAnswer NotIndexed(RepoName? repo, string note) => new(DuplicatesState.NotIndexed, repo, IndexCommit: null, Base: null, Head: null, Checked: 0, [], note);
}
