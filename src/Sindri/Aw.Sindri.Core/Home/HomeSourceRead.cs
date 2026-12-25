namespace Aw.Sindri.Core.Home;

/// <summary>How one source's read went in one pass (issue 5250). A source that was not read says nothing about its decisions: none of them is cleared or answered by its silence.</summary>
/// <param name="Name">The source's name.</param>
/// <param name="Ok">True when the read gave the source's whole current list.</param>
/// <param name="Reason">Why it could not be read, in one line; null when <paramref name="Ok"/>.</param>
public sealed record HomeSourceRead(string Name, bool Ok, string? Reason = null)
{
    /// <summary>True when <see cref="Ok"/> is false because the source is not set up on this box: nothing failed, and its rows still stay as they were.</summary>
    public bool NotSetUp { get; init; }

    /// <summary>What the keys of the decisions this read covered start with, when the source read only a part of what it can report (one aw-meta team of several); null for a read of everything. The source counts as not read for a decision with any other key.</summary>
    public string? KeyPrefix { get; init; }

    /// <summary>Every key prefix this read covered when the source read a subset of teams (issue 5471); null when not restricted to a list. When set (including empty), the source counts as not read for any key that matches none of these prefixes.</summary>
    public IReadOnlyList<string>? KeyPrefixes { get; init; }
}
