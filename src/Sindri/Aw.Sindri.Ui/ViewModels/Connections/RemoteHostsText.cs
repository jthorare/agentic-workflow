namespace Aw.Sindri.Ui.ViewModels.Connections;

/// <summary>The Remote hosts section's own copy (<see cref="Labels"/>) as its views bind it: compiled bindings resolve public members only, and the labels stay internal.</summary>
internal sealed class RemoteHostsText
{
    /// <summary>The one instance.</summary>
    internal static RemoteHostsText Instance { get; } = new();

    /// <summary><see cref="Labels.RemoteHostsTitle"/>.</summary>
    public string Title { get; } = Labels.RemoteHostsTitle;

    /// <summary><see cref="Labels.RemoteHostWatermark"/>.</summary>
    public string Watermark { get; } = Labels.RemoteHostWatermark;

    /// <summary><see cref="Labels.RemoteHostAddBoxName"/>.</summary>
    public string AddBoxName { get; } = Labels.RemoteHostAddBoxName;

    /// <summary><see cref="Labels.RemoteHostSuggestionsName"/>.</summary>
    public string SuggestionsName { get; } = Labels.RemoteHostSuggestionsName;

    /// <summary><see cref="Labels.RemoteHostAdd"/>.</summary>
    public string Add { get; } = Labels.RemoteHostAdd;

    /// <summary><see cref="Labels.RemoteHostAddName"/>.</summary>
    public string AddName { get; } = Labels.RemoteHostAddName;

    /// <summary><see cref="Labels.RemoteHostConnect"/>.</summary>
    public string Connect { get; } = Labels.RemoteHostConnect;

    /// <summary><see cref="Labels.RemoteHostDisconnect"/>.</summary>
    public string Disconnect { get; } = Labels.RemoteHostDisconnect;

    /// <summary><see cref="Labels.RemoteHostUse"/>.</summary>
    public string Use { get; } = Labels.RemoteHostUse;

    /// <summary><see cref="Labels.RemoteHostInUse"/>.</summary>
    public string InUse { get; } = Labels.RemoteHostInUse;

    /// <summary><see cref="Labels.RemoteHostForget"/>.</summary>
    public string Forget { get; } = Labels.RemoteHostForget;

    /// <summary><see cref="Labels.RemoteHostKeep"/>.</summary>
    public string Keep { get; } = Labels.RemoteHostKeep;

    /// <summary><see cref="Labels.RemoteHostUseThisComputer"/>.</summary>
    public string UseThisComputer { get; } = Labels.RemoteHostUseThisComputer;
}
