using Avalonia.Controls;
using Avalonia.Input.Platform;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Terminal;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>What a paste puts into the agent's terminal: a file, a picture or text.</summary>
internal sealed partial class BoardCardDetailPanel
{
    private async Task AttachOrKeyAsync(BoardHubViewModel hub, string name, string? symbol)
    {
        var version = hub.DetailTerminal.TargetVersion;
        if (!await TerminalFiles.TryAttach(hub.DetailTerminal, TopLevel.GetTopLevel(this)?.Clipboard).ConfigureAwait(true) && hub.DetailTerminal.TargetVersion == version)
        {
            _ = await hub.SendDetailKey(name, symbol).ConfigureAwait(true);
        }
    }

    private async Task PasteIntoChatAsync(BoardHubViewModel hub)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        if (await TerminalFiles.TryAttach(hub.DetailTerminal, clipboard).ConfigureAwait(true))
        {
            return;
        }

        string? text;
        try
        {
            text = await clipboard.TryGetTextAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is TimeoutException or System.Runtime.InteropServices.ExternalException or IOException or InvalidOperationException or ObjectDisposedException or OperationCanceledException)
        {
            return;
        }

        if (!string.IsNullOrEmpty(text))
        {
            _ = await hub.SendDetailPaste(text).ConfigureAwait(true);
        }
    }
}
