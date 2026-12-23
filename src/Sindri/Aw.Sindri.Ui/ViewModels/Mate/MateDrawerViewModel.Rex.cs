namespace Aw.Sindri.Ui.ViewModels.Mate;

/// <summary>The Mate's Open in Rex.</summary>
internal sealed partial class MateDrawerViewModel
{
    /// <summary>Focuses the Mate's live Rex terminal block in Rex.app (<see cref="RexOpens"/> keeps two presses to one request).</summary>
    /// <returns>When the focus request completed.</returns>
    internal async Task OpenInRex()
    {
        if (_apiUrl() is not { } url || string.IsNullOrWhiteSpace(_rexBlock))
        {
            return;
        }

        RexNote = Labels.RexOpening;
        var focused = await _api.FocusRexOnce(url, _rexBlock, CancellationToken.None).ConfigureAwait(true);
        RexNote = focused.IsError ? Labels.BoardRexFailed(focused.Error) : string.Empty;
    }
}
