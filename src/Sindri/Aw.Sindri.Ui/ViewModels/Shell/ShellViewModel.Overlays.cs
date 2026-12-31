using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.ViewModels.Palette;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The shell's overlays (UI spec §8): the command palette and the shortcuts sheet, built in the constructor.</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The command palette (§8: ⌘K).</summary>
    public CommandPaletteViewModel Palette { get; }

    /// <summary>The shortcuts sheet (§8: ?).</summary>
    public ShortcutsViewModel Shortcuts { get; }

    // The live sessions for the palette; a read that fails leaves its Agents section out.
    private async Task<IReadOnlyList<SessionRowView>> ReadPaletteAgents()
    {
        if (Health.ApiUrl() is not { } url)
        {
            return [];
        }

        var read = await _api.Sessions(url, new SessionQuery(), CancellationToken.None).ConfigureAwait(true);
        return read.IsError ? [] : read.Value.Sessions;
    }
}
