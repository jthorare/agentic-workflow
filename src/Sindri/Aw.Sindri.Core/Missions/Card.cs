namespace Aw.Sindri.Core.Missions;

/// <summary>Who merges a card's pull request.</summary>
internal enum CardMerge
{
    /// <summary>The owner.</summary>
    Me,

    /// <summary>Sindri, on its own.</summary>
    Auto,
}

/// <summary>A card's merge switch and who set it.</summary>
/// <param name="Stage">The stage id.</param>
/// <param name="Merge">Who merges; <see cref="CardMerge.Me"/> by default.</param>
/// <param name="MergeSetBy">The person, session or Mate that set it; null while it is the default.</param>
internal sealed record Card(string Stage, CardMerge Merge = CardMerge.Me, string? MergeSetBy = null)
{
    /// <summary>The card under a new revision. A changed stage goes back to the default switch (agent default).</summary>
    /// <param name="stageChanged">Whether the revision changed the stage's write scope or needs.</param>
    internal Card Revised(bool stageChanged) => throw new NotSupportedException();
}
