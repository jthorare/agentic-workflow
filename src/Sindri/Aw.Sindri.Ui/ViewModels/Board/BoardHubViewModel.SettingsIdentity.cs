using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The board's name and icon in Board Settings (<see cref="BoardHubViewModel"/>, continued; issue 6105).</summary>
internal sealed partial class BoardHubViewModel
{
    private static readonly IReadOnlyList<string> _iconChoices = ["📋", "🚀", "🐛", "⚡", "🎯", "🔧", "📦", "✨"];
    private bool _savingLayout;

    /// <summary>The shown board's icon, or empty.</summary>
    public string BoardIcon { get; private set { Set(ref field, value); OnChanged(nameof(BoardDisplayName)); } } = string.Empty;

    /// <summary>The icon and the name, or the name alone.</summary>
    public string BoardDisplayName => BoardIcon.Length > 0 ? $"{BoardIcon} {BoardName}" : BoardName;

    /// <summary>The icon typed in Board Settings.</summary>
    public string DraftIcon { get; set => Set(ref field, value); } = string.Empty;

    /// <summary>The name typed in Board Settings.</summary>
    public string DraftName { get; set => Set(ref field, value); } = string.Empty;

    /// <summary>Why the last rename or icon change was refused, or empty.</summary>
    public string NameError { get; private set { Set(ref field, value); OnChanged(nameof(HasNameError)); } } = string.Empty;

    /// <summary>Whether <see cref="NameError"/> has something to say.</summary>
    public bool HasNameError => NameError.Length > 0;

    /// <summary>False while a change is being saved.</summary>
    public bool CanSaveLayout => !_savingLayout;

#pragma warning disable CA1822, MA0041 // fixed choices are a property because the view binds them
    /// <summary>The icons offered as buttons.</summary>
    public IReadOnlyList<string> IconChoices => _iconChoices;
#pragma warning restore CA1822, MA0041

    internal Task SetIconAsync(string? icon, CancellationToken cancellationToken)
    {
        var clean = BoardText.CleanIcon(icon);
        return SaveIdentityAsync(new SetBoardLayoutBody(Icon: clean.Length > 0 ? clean : null, SetIcon: true), "set the board icon",
            updated => { DraftIcon = BoardText.CleanIcon(updated.Icon); return DraftIcon.Length > 0 ? Labels.BoardSettingsIconSaved : Labels.BoardSettingsIconCleared; }, cancellationToken);
    }

    internal Task SaveNameAsync(CancellationToken cancellationToken)
    {
        var name = BoardText.Clean(DraftName);
        return name.Length == 0 ? Task.CompletedTask : SaveIdentityAsync(new SetBoardLayoutBody(Name: name), "rename the board",
            updated => { DraftName = BoardText.Clean(updated.Name); return Labels.BoardSettingsNameSaved; }, cancellationToken);
    }

    private void FillIdentityDrafts() => (NameError, DraftName, DraftIcon) = (string.Empty, BoardName, BoardIcon);

    private void ShowSelectedIcon() => BoardIcon = SelectedBoard?.Icon ?? string.Empty;

    private async Task SaveIdentityAsync(SetBoardLayoutBody body, string action, Func<BoardRowView, string> okText, CancellationToken cancellationToken)
    {
        if (_savingLayout || _board is not { } boardId || _url is not { } url)
        {
            return;
        }

        _savingLayout = true;
        OnChanged(nameof(CanSaveLayout));
        (SettingsError, SettingsStatus, NameError) = (string.Empty, string.Empty, string.Empty);
        try
        {
            var updated = await _api.SetBoardLayout(url, boardId, body, cancellationToken).ConfigureAwait(true);
            // why: another board may have been picked while this one saved: nothing said about this one goes in its fields
            var stillShown = string.Equals(_board, boardId, StringComparison.Ordinal);
            if (updated.IsError)
            {
                NameError = stillShown ? Labels.BoardActionFailed(action, updated.Error) : NameError;
                return;
            }

            if (stillShown)
            {
                SettingsStatus = updated.Value.Board is { } row ? okText(row) : string.Empty;
            }

            await Refresh(url, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _savingLayout = false;
            OnChanged(nameof(CanSaveLayout));
        }
    }
}
