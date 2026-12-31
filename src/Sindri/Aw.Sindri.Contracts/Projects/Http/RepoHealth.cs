namespace Aw.Sindri.Contracts.Projects.Http;

/// <summary>
/// A repo's index state as the Health card words it (code index spec §7.3): the facade's file state with 'stale', 'building', 'waiting' and 'queued' laid over it from the live head and the build jobs, and the embeddings
/// layer's progress as a percent. Counts and words only.
/// </summary>
/// <param name="Repo">The repo.</param>
/// <param name="State">missing, damaged, ok, stale (the head moved past the index), building (a build job runs), waiting (a failed build holds the next one) queued (no index yet, the head is on the default branch or the checkout has a default-branch tip to build from, and code-index-main-move is not paused, so it starts the first build on its next tick; #3342, #3399, #3181) or unbuildable (no index yet, the head off its default branch and no default branch to build from, so no first build can ever run; #3187), or off (the profile turns the code index off).</param>
/// <param name="EmbeddingsPercent">The share of embeddable symbols that have a vector, or null when the layer states no count.</param>
/// <param name="Waiting">What the next build waits for: 'retrying in N min' while the state is waiting, ‘QueuedWords’ while it is queued and needs no look (#3515), else null.</param>
public sealed record RepoHealth(string Repo, string State, int? EmbeddingsPercent, string? Waiting)
{
    /// <summary>True when code-index-main-move is paused and this repo has no build coming (no index, behind main or in backoff): the card says so and names the resume, as doctor does (#3561). Set by ‘Unqueued’.</summary>
    public bool Paused { get; init; }
    /// <summary>True when doctor has a problem row for the repo (issue #3430): the System card reads this, not the state word, so a new busy state needs no app change.</summary>
    public bool NeedsLook { get; init; }
    /// <summary>Doctor's words for the problem that set ‘NeedsLook’ ("demo: code index is behind main; code-index-main-move rebuilds it on its next tick"), or null when the repo needs no look (#3515): the app shows these on the repo's line, so it keeps no list of its own.</summary>
    public string? LookWords { get; init; }
}
