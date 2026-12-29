using Aw.Kernel;
using Aw.Sindri.Ui.Api.Search;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.ViewModels.Palette;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The shell's overlays (UI spec §8): the command palette and the shortcuts sheet, built in the constructor.</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The command palette (§8: ⌘K).</summary>
    public CommandPaletteViewModel Palette { get; }

    /// <summary>The shortcuts sheet (§8: ?).</summary>
    public ShortcutsViewModel Shortcuts { get; }

    // What Sindri keeps for a typed text; with no control plane there is nothing to name as unread either.
    private async Task<Result<SearchAnswer>> SearchPalette(string query, CancellationToken cancellationToken) => Health.ApiUrl() is { } url
        ? await _api.Search(url, query, cancellationToken).ConfigureAwait(true)
        : new SearchAnswer([], [], []);

    // The live sessions for the palette; null when the read failed, so the palette says so.
    private async Task<IReadOnlyList<SessionRowView>?> ReadPaletteAgents()
    {
        if (Health.ApiUrl() is not { } url)
        {
            return [];
        }

        var read = await _api.Sessions(url, new SessionQuery(), CancellationToken.None).ConfigureAwait(true);
        return read.IsError ? null : read.Value.Sessions;
    }
}
