using Aw.Kernel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Finds the question of a card. A notification names the card, and the question's row names the run.</summary>
internal static class CardQuestion
{
    /// <summary>Reads the card's runs and picks the row that asks for one of them.</summary>
    /// <param name="api">Sindri.</param>
    /// <param name="address">Where it listens.</param>
    /// <param name="card">The card.</param>
    /// <param name="rows">What waits now.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The row, or null when none or more than one asks: then nobody can say which one was meant.</returns>
    internal static async Task<Result<NeedsYouRowView?>> Find(
        SindriApiClient api, Uri address, string card, IReadOnlyList<NeedsYouRowView> rows, CancellationToken cancellationToken)
    {
        var read = await api.GetCardReplies(address, card, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var runs = (read.Value.Links ?? [])
            .Where(static l => string.Equals(l.Kind, "run", StringComparison.Ordinal))
            .Select(static l => $"question:{l.Reference}:").ToList();
        var found = rows.Where(row => runs.Exists(run => row.Id.StartsWith(run, StringComparison.Ordinal))).Take(2).ToList();
        return found.Count == 1 ? found[0] : null;
    }
}
