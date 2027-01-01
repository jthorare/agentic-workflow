namespace Aw.Sindri.Core.WaitingNotices;

/// <summary>The rows that became due together. Only a single wait can carry an actionable target.</summary>
/// <param name="Identity">The same rows give the same identity.</param>
/// <param name="Count">How many rows.</param>
/// <param name="Boards">The names of the boards they are on, each once, sorted; a row on no board adds none.</param>
/// <param name="Unboarded">How many of the rows are on no board that could be named.</param>
/// <param name="DeepLink">Where the app should open.</param>
/// <param name="At">When they were told.</param>
/// <param name="CardTitle">The one waiting card's title; null when the banner counts instead.</param>
public sealed record WaitingBatch(string Identity, int Count, IReadOnlyList<string> Boards, int Unboarded, string DeepLink,
    DateTimeOffset At, string? CardTitle = null)
{
    /// <summary>Only an explicitly low-risk question permits a reply from a notification.</summary>
    public bool? HighRisk { get; init; }

    /// <summary>The waiting row or card to open.</summary>
    public string? Target { get; init; }

    /// <summary>The single question's headline if there is no card.</summary>
    public string? Title { get; init; }

    /// <summary>Why this row waits.</summary>
    public string? Summary { get; init; }

    /// <summary>Gets how many things wait now, the ones told before included; <see cref="Count"/> holds the new ones only.</summary>
    public int Total { get; init; }

    /// <summary>Gets a value indicating whether <see cref="Total"/> misses the asking agents, because they could not be read.</summary>
    public bool Partial { get; init; }
}
