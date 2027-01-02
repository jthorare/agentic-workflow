using System.Collections.Concurrent;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>The warnings that the presses of a switch got (issue 5696). In memory only: after a restart the warning is shown again.</summary>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class CardSwitchWarnings
{
    private readonly ConcurrentDictionary<BoardCardId, (CardSwitchWarning Shown, string Request)> _shown = new();

    /// <summary>Whether an earlier press got this same warning; else remembers it. The same request sent again is the first press still. The caller holds the card's lock.</summary>
    internal bool Confirmed(BoardCardId card, CardSwitchWarning warning, string request)
    {
        if (_shown.TryGetValue(card, out var earlier) && earlier.Shown == warning)
        {
            return !string.Equals(earlier.Request, request, StringComparison.Ordinal);
        }

        _shown[card] = (warning, request);
        return false;
    }

    internal void Forget(BoardCardId card) => _ = _shown.TryRemove(card, out _);
}
