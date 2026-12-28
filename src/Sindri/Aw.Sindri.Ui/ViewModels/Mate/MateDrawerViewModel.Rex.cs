namespace Aw.Sindri.Ui.ViewModels.Mate;

/// <summary>The Mate's Open in Rex.</summary>
internal sealed partial class MateDrawerViewModel
{
    private bool _openingInRex;

    /// <summary>Focuses the Mate's live Rex terminal block in Rex.app; a second call before the answer does nothing.</summary>
    /// <returns>When the focus request completed.</returns>
    internal async Task OpenInRex()
    {
        if (_openingInRex || _apiUrl() is not { } url || string.IsNullOrWhiteSpace(_rexBlock))
        {
            return;
        }

        _openingInRex = true;
        try
        {
            RexNote = Labels.RexOpening;
            var focused = await _api.FocusRex(url, _rexBlock, CancellationToken.None).ConfigureAwait(true);
            RexNote = focused.IsError ? Labels.BoardRexFailed(focused.Error) : string.Empty;
        }
        finally
        {
            _openingInRex = false;
        }
    }
}
