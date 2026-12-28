namespace Aw.Sindri.Core.WaitingNotices;

/// <summary>The rows that became due together. It holds no question, title or reason, so no teller can show one.</summary>
/// <param name="Identity">The same rows give the same identity.</param>
/// <param name="Count">How many rows.</param>
/// <param name="Boards">The names of the boards they are on, each once, sorted; a row on no board adds none.</param>
/// <param name="Unboarded">How many of the rows are on no board that could be named.</param>
/// <param name="DeepLink">Where the app should open.</param>
/// <param name="At">When they were told.</param>
/// <param name="CardTitle">The one waiting card's title; null when the banner counts instead.</param>
public sealed record WaitingBatch(string Identity, int Count, IReadOnlyList<string> Boards, int Unboarded, string DeepLink, DateTimeOffset At, string? CardTitle = null)
{
    /// <summary>Gets how many things wait now, the ones told before included; <see cref="Count"/> holds the new ones only.</summary>
    public int Total { get; init; }

    /// <summary>Gets a value indicating whether <see cref="Total"/> misses the asking agents, because they could not be read.</summary>
    public bool Partial { get; init; }
}
