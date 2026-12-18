namespace Aw.Sindri.Core.Home;

/// <summary>Where a Boards read of aw-meta came from, or why it has nothing (D12).</summary>
public enum MetaReadOutcome
{
    /// <summary>Read from the team's meta.db, opened read-only.</summary>
    Database,

    /// <summary>Read through the aw-meta program: the db was missing, older than the reader needs, newer than it knows, or failed to read.</summary>
    Cli,

    /// <summary>Neither the db nor the program could be read; the read's Problem says why.</summary>
    Unavailable,

    /// <summary>The team name or pull request number was not valid, so nothing was opened or run; the read's Problem says why.</summary>
    Refused,

    /// <summary>A board read found nothing to read: the aw-meta program is missing, or aw-meta has no team on this box; the read's Problem says which.</summary>
    NotSetUp,
}
