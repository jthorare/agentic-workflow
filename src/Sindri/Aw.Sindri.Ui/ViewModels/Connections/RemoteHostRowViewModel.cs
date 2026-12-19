using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Connections;

/// <summary>
/// One remote host on the Connections page. It is kept by its host across reads and updated in place, so a control with focus keeps it. It maps a
/// <see cref="RemoteHostRow"/> to words (a state chip with text, never colour alone; the keeper's reason as it came) and asks its section to run the
/// row's actions. It holds no pair code and no token: the app never has them.
/// </summary>
internal sealed class RemoteHostRowViewModel : ObservableObject
{
    private readonly RemoteHostsViewModel _section;

    internal RemoteHostRowViewModel(RemoteHostRow row, RemoteHostsViewModel section)
    {
        (Row, _section) = (row, section);
        Derive();
    }

    /// <summary>The host as last reported.</summary>
    internal RemoteHostRow Row { get; private set; }

    /// <summary>The section's copy.</summary>
    public RemoteHostsText Text { get; } = RemoteHostsText.Instance;

    /// <summary>The ssh host.</summary>
    public string Host => Row.Host;

    /// <summary>What ssh resolves the host to; empty before the first connect.</summary>
    public string TargetText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the target is known.</summary>
    public bool HasTarget => TargetText.Length > 0;

    /// <summary>The state as a word: Connected, Connecting…, Reconnecting…, Needs you or Disconnected.</summary>
    public string ChipText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True while connected.</summary>
    public bool IsConnected { get; private set => Set(ref field, value); }

    /// <summary>True while the keeper stopped on something only the person can fix.</summary>
    public bool IsNeedsYou { get; private set => Set(ref field, value); }

    /// <summary>The keeper's reason as it came (ssh's own words and the fix), then its code; empty when there is none.</summary>
    public string ReasonText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when there is a reason to show.</summary>
    public bool HasReason => ReasonText.Length > 0;

    /// <summary>True when Connect applies: no keeper runs, or it stopped needing the person.</summary>
    public bool CanConnect { get; private set => Set(ref field, value); }

    /// <summary>True when Disconnect applies: a keeper runs or is trying.</summary>
    public bool CanDisconnect { get; private set => Set(ref field, value); }

    /// <summary>True when Use this host applies: connected and not the one in use.</summary>
    public bool CanUse { get; private set => Set(ref field, value); }

    /// <summary>True while the app shows this host.</summary>
    public bool InUse { get; private set => Set(ref field, value); }

    /// <summary>True while an action of this row runs.</summary>
    public bool IsBusy { get; private set => Set(ref field, value); }

    /// <summary>True while an action can start.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>The last action's failure; empty when there is none.</summary>
    public string ErrorText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when there is a failure to show.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary>True while Forget asks first.</summary>
    public bool IsConfirmingForget
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(IsNotConfirming));
        }
    }

    /// <summary>True while Forget is not asking (the ordinary actions show).</summary>
    public bool IsNotConfirming => !IsConfirmingForget;

    /// <summary>The Forget question.</summary>
    public string ForgetAsk => Labels.RemoteHostForgetAsk(Host);

    /// <summary>The row's accessible name.</summary>
    public string AccessibleName => Labels.RemoteHostRowName(Host, ChipText);

    /// <summary>Connect's accessible name.</summary>
    public string ConnectName => Labels.RemoteHostActionName(Labels.RemoteHostConnect, Host);

    /// <summary>Disconnect's accessible name.</summary>
    public string DisconnectName => Labels.RemoteHostActionName(Labels.RemoteHostDisconnect, Host);

    /// <summary>Use this host's accessible name.</summary>
    public string UseName => Labels.RemoteHostActionName(Labels.RemoteHostUse, Host);

    /// <summary>Forget's accessible name.</summary>
    public string ForgetName => Labels.RemoteHostActionName(Labels.RemoteHostForget, Host);

    /// <summary>The Forget confirmation's accessible name.</summary>
    public string ForgetConfirmName => Labels.RemoteHostActionName(Labels.RemoteHostForget, Host);

    /// <summary>The confirmation's way out, named with the host.</summary>
    public string KeepName => Labels.RemoteHostActionName(Labels.RemoteHostKeep, Host);

    /// <summary>The "In use" mark's accessible name.</summary>
    public string InUseName => Labels.RemoteHostActionName(Labels.RemoteHostInUse, Host);

    /// <summary>Takes the host's newer state.</summary>
    /// <param name="row">The host as the port reports it now.</param>
    internal void Apply(RemoteHostRow row)
    {
        Row = row;
        Derive();
    }

    /// <summary>Marks whether the app shows this host.</summary>
    /// <param name="inUse">True when it does.</param>
    internal void MarkInUse(bool inUse)
    {
        InUse = inUse;
        Derive();
    }

    /// <summary>Marks an action as running or done.</summary>
    /// <param name="busy">True while it runs.</param>
    internal void MarkBusy(bool busy)
    {
        IsBusy = busy;
        OnChanged(nameof(IsIdle));
    }

    /// <summary>Shows what the last action said (a refusal); empty clears it.</summary>
    /// <param name="text">The words.</param>
    internal void ShowError(string text)
    {
        ErrorText = text;
        OnChanged(nameof(HasError));
    }

    /// <summary>Connects the host.</summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>A task that completes when the row shows the first state after connecting.</returns>
    internal Task Connect(CancellationToken cancellationToken) => _section.Connect(Host, cancellationToken);

    /// <summary>Stops the host's keeper.</summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>A task that completes when it stopped.</returns>
    internal Task Disconnect(CancellationToken cancellationToken) => _section.Disconnect(this, forget: false, cancellationToken);

    /// <summary>Points the app at the host.</summary>
    internal void Use() => _section.UseHost(Host);

    /// <summary>Asks once before forgetting.</summary>
    internal void AskForget() => IsConfirmingForget = true;

    /// <summary>Withdraws the Forget question.</summary>
    internal void KeepHost() => IsConfirmingForget = false;

    /// <summary>Forgets the host: its keeper stops and its pairing leaves this computer.</summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>A task that completes when it is done.</returns>
    internal async Task ConfirmForget(CancellationToken cancellationToken)
    {
        IsConfirmingForget = false;
        await _section.Disconnect(this, forget: true, cancellationToken).ConfigureAwait(true);
    }

    private void Derive()
    {
        var phase = Row.Phase;
        ChipText = phase switch
        {
            RemoteHostPhase.Connected => Labels.RemoteHostConnected,
            RemoteHostPhase.Connecting => Labels.RemoteHostConnecting,
            RemoteHostPhase.Reconnecting => Labels.RemoteHostReconnecting,
            RemoteHostPhase.NeedsYou => Labels.RemoteHostNeedsYou,
            _ => Labels.RemoteHostDisconnected,
        };
        TargetText = Row.Target ?? string.Empty;
        IsConnected = phase == RemoteHostPhase.Connected;
        IsNeedsYou = phase == RemoteHostPhase.NeedsYou;
        ReasonText = phase is RemoteHostPhase.NeedsYou or RemoteHostPhase.Reconnecting ? ReasonWords(Row) : string.Empty;
        CanConnect = phase is RemoteHostPhase.Disconnected or RemoteHostPhase.NeedsYou;
        CanDisconnect = phase is RemoteHostPhase.Connecting or RemoteHostPhase.Connected or RemoteHostPhase.Reconnecting;
        CanUse = IsConnected && !InUse;
        foreach (var name in new[] { nameof(HasTarget), nameof(HasReason), nameof(AccessibleName) })
        {
            OnChanged(name);
        }
    }

    // The keeper's reason as it came, then its code (SND-REMOTE-011 for a host key: the reason tells the person to run ssh once in a terminal).
    private static string ReasonWords(RemoteHostRow row) => (row.Reason, row.Code) switch
    {
        ({ Length: > 0 } reason, { Length: > 0 } code) => reason + " (" + code + ")",
        ({ Length: > 0 } reason, _) => reason,
        (_, { Length: > 0 } code) => code,
        _ => string.Empty,
    };
}
