using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The Board | List switcher (<see cref="BoardHubViewModel"/>, continued): the rollback flag, the pick and its keys.</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>Reads the rollback flag and the remembered pick.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when they are applied.</returns>
    internal async Task Restore(CancellationToken cancellationToken)
    {
        UiPreferences stored;
        try
        {
            stored = await _preferences.Load(cancellationToken).ConfigureAwait(true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;   // the defaults stand: the switcher on, the list picked
        }

        (IsEnabled, _picked) = (stored.BoardHubEnabled, string.Equals(stored.WorkLayout, UiPreferences.BoardLayout, StringComparison.Ordinal));
        Changed(_layoutProperties);
    }

    /// <summary>Picks a side of the switcher and remembers it. With the flag off nothing is picked.</summary>
    /// <param name="board">True for the board.</param>
    internal void Choose(bool board)
    {
        if (!IsEnabled || _picked == board)
        {
            return;
        }

        _picked = board;
        Changed(_layoutProperties);
        _ = _preferences.Update(p => p with { WorkLayout = board ? UiPreferences.BoardLayout : UiPreferences.ListLayout });
    }

    /// <summary>`V`: the other side.</summary>
    internal void Toggle() => Choose(!IsBoard);

    /// <summary>A key on the switcher: Left and Right move to the other side, Home to Board, End to List.</summary>
    /// <param name="key">Left, Right, Home or End.</param>
    /// <returns>True when it is a switcher key.</returns>
    internal bool MoveTab(string key)
    {
        switch (key)
        {
            case "Left" or "Right":
                Toggle();
                return true;
            case "Home":
                Choose(board: true);
                return true;
            case "End":
                Choose(board: false);
                return true;
            default:
                return false;
        }
    }
}
