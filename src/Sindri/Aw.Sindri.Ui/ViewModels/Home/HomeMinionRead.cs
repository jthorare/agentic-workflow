using Aw.Sindri.Ui.Api.Home;

namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>One read of the minion queue, as <see cref="HomeRowsViewModel"/> shows it.</summary>
/// <param name="Pages">Every page of the read, in order.</param>
/// <param name="Truncated">True when the read stopped at the page cap with another cursor still open.</param>
/// <param name="Failed">True when the queue could not be read: its rows from the last read stay.</param>
internal sealed record HomeMinionRead(IReadOnlyList<HomeView> Pages, bool Truncated = false, bool Failed = false)
{
    /// <summary>No minion queue: no rows of its own.</summary>
    public static HomeMinionRead None { get; } = new([]);
}
