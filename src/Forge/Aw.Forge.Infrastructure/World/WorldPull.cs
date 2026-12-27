using Aw.Forge.Core.Pulls;

namespace Aw.Forge.Infrastructure.World;

/// <summary>One pull request in the file/fake forge.</summary>
internal sealed class WorldPull
{
    public string Host { get; set; } = string.Empty;

    public string Owner { get; set; } = string.Empty;

    public string Repo { get; set; } = string.Empty;

    public int Number { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public string Author { get; set; } = string.Empty;

    public DateTimeOffset? OpenedAt { get; set; }

    public PullStatus Status { get; set; } = PullStatus.Open;

    public bool Draft { get; set; }

    public List<string> Labels { get; set; } = [];

    public string BaseRef { get; set; } = string.Empty;

    public string BaseSha { get; set; } = string.Empty;

    public string HeadRef { get; set; } = string.Empty;

    public string HeadSha { get; set; } = string.Empty;

    public string? HeadRemote { get; set; }

    public bool Fork { get; set; }

    public bool? Mergeable { get; set; } = true;

    public string? ReviewDecision { get; set; }

    public ChecksState Checks { get; set; } = ChecksState.None;

    public string ChecksSha { get; set; } = string.Empty;

    public List<string> Failing { get; set; } = [];

    public int PassedChecks { get; set; }

    public int PendingChecks { get; set; }

    public List<WorldRun>? Runs { get; set; }

    public List<WorldFile> Files { get; set; } = [];

    public bool FilesCapReached { get; set; }

    public Dictionary<string, string> Logs { get; set; } = [];

    public List<WorldThread> Threads { get; set; } = [];

    public int NextComment { get; set; } = 1;

    public int Reruns { get; set; }

    public int Stamp { get; set; }

    public string? MergedSha { get; set; }

    /// <summary>The repository's immutable id, for a strict observation; 0 until seeded.</summary>
    public long RepoId { get; set; }

    /// <summary>The merge base, for a strict observation; null until seeded.</summary>
    public string? MergeBase { get; set; }

    /// <summary>The base branch's required checks; null means the policy is unknown.</summary>
    public List<WorldRequired>? Required { get; set; }

    /// <summary>A head the next observation moves to between its two target reads.</summary>
    public string? MoveHeadTo { get; set; }

    /// <summary>A base tip the next observation moves to between its two target reads.</summary>
    public string? MoveBaseTo { get; set; }
}
