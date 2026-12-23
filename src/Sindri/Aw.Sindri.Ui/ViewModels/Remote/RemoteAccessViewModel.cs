using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Components;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.ViewModels.Remote;

/// <summary>
/// Settings' Remote access card: on or off, what listens, the paired devices (each removable, after a question) and whether the computer stays awake.
/// The phone app builds its own ssh tunnel, so the command is only for another computer.
/// Pairing appends no event and a stopped Sindri sends none, so the card also reads again every few seconds while it is shown.
/// </summary>
/// <param name="url">The API's base URL, or null while it isn't known.</param>
/// <param name="api">The API.</param>
/// <param name="clock">The clock; times are worded in its time zone.</param>
/// <param name="clipboard">Where Copy puts the ssh command.</param>
/// <param name="mac">Whether this computer is a Mac, where ssh is off until a person turns it on.</param>
internal sealed partial class RemoteAccessViewModel(Func<Uri?> url, ISindriApi api, TimeProvider clock, IClipboard clipboard, bool mac) : ObservableObject
{
    private static readonly TimeSpan _every = TimeSpan.FromSeconds(5);

    private RemoteStatusView? _status;
    private string? _removed;
    private bool _watching;
    private string? _asked;
    private int _reads;

    /// <summary>False until Sindri answered, and on a Sindri without the routes: the card is not drawn.</summary>
    public bool IsAvailable => HasStatus || HasError;

    /// <summary>False while no status was read (a refused read): no switch and no devices, only the reason.</summary>
    public bool HasStatus => _status is not null;

    /// <summary>Whether remote access is on.</summary>
    public bool IsOn => _status?.Enabled ?? false;

    /// <summary>On a Mac, the setting ssh needs; empty elsewhere. The page only says it and switches nothing.</summary>
    public string MacText { get; } = mac ? "On this Mac, ssh needs Remote Login switched on: System Settings, General, Sharing." : string.Empty;

    /// <summary>True when the Mac line is drawn.</summary>
    public bool HasMacText => MacText.Length > 0;

    /// <summary>The command's copy button.</summary>
    public CopyAction Copy { get; } = new(clipboard, clock, "Copy the ssh command");

    /// <summary>Why the last read failed; empty once one worked.</summary>
    public string ReadError { get; private set; } = string.Empty;

    /// <summary>Why the last switch or removal failed; it stays until the next one.</summary>
    public string ChangeError { get; private set; } = string.Empty;

    /// <summary>The failure that is drawn: a change's before a read's.</summary>
    public string ErrorText => ChangeError.Length > 0 ? ChangeError : ReadError;

    /// <summary>True when the failure is drawn.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary>What a person can do when no status could be read; empty once one was.</summary>
    public string HelpText => !HasStatus && ReadError.Length > 0 ? "If this stays, run 'sindri restart' on this computer, then try again." : string.Empty;

    /// <summary>True when the help and the retry button are drawn.</summary>
    public bool HasHelp => HelpText.Length > 0;

    /// <summary>True while a write runs.</summary>
    public bool IsBusy { get; private set; }

    internal async Task Refresh(CancellationToken cancellationToken)
    {
        if (url() is not { } address)
        {
            return;
        }

        var read = ++_reads;
        var status = await api.RemoteStatus(address, cancellationToken).ConfigureAwait(true);
        if (read != _reads)
        {
            return;   // a newer read or write answers
        }

        if (status.IsError)
        {
            // what was read before is no longer known to be true: a stopped Sindri listens to nobody
            ReadError = OlderSindri.IsNotServed(status.Error) ? string.Empty : status.Error.Message;
            _status = null;
            Devices.Clear();
            Notify();
            return;
        }

        ReadError = string.Empty;
        Show(status.Value);
    }

    internal async Task Watch(Func<bool> shown, CancellationToken cancellationToken)
    {
        if (_watching)
        {
            return;
        }

        _watching = true;
        try
        {
            while (shown())
            {
                await Task.Delay(_every, clock, cancellationToken).ConfigureAwait(true);
                if (shown())
                {
                    await Refresh(cancellationToken).ConfigureAwait(true);
                }
            }
        }
        finally
        {
            _watching = false;
        }
    }

    internal Task Toggle(CancellationToken cancellationToken) => Write(
        async address =>
        {
            var answer = await api.SetRemote(address, !IsOn, cancellationToken).ConfigureAwait(true);
            if (answer.IsError)
            {
                return answer.Error.Message;
            }

            _reads++;
            ReadError = string.Empty;
            Show(answer.Value);
            return string.Empty;
        },
        cancellationToken);

    internal Task CopyTunnel(CancellationToken cancellationToken) => Copy.Run(TunnelText, cancellationToken);

    // The page is left: the next visit shows what is true then, not the last click's question or answer.
    internal void Leave()
    {
        (_asked, _removed, ChangeError) = (null, null, string.Empty);
        MarkAsked();
        Notify();
    }

    internal void AskRemove(string device)
    {
        _asked = device;
        _removed = null;
        MarkAsked();
        Notify();
    }

    internal void KeepDevice()
    {
        _asked = null;
        MarkAsked();
        Notify();
    }

    internal Task Remove(CancellationToken cancellationToken) => _asked is not { } device
        ? Task.CompletedTask
        : Write(
            async address =>
            {
                var removed = await api.RevokeRemoteDevice(address, device, cancellationToken).ConfigureAwait(true);
                if (removed.IsError)
                {
                    return removed.Error.Message;
                }

                _asked = null;
                if (Devices.FirstOrDefault(d => string.Equals(d.Id, device, StringComparison.Ordinal)) is { } row)
                {
                    _removed = row.Label;
                    _ = Devices.Remove(row);
                }

                await Refresh(cancellationToken).ConfigureAwait(true);
                return string.Empty;
            },
            cancellationToken);

    /// <summary>Shows that a click failed in a way the API did not answer.</summary>
    internal void Crashed()
    {
        ChangeError = "That did not work. Try again.";
        Notify();
    }

    // One write at a time: a second click while one runs does nothing. After a failed one the card is read again, since part of it may have happened.
    private async Task Write(Func<Uri, Task<string>> call, CancellationToken cancellationToken)
    {
        if (IsBusy || url() is not { } address)
        {
            return;
        }

        IsBusy = true;
        ChangeError = string.Empty;
        _removed = null;
        Notify();
        try
        {
            ChangeError = await call(address).ConfigureAwait(true);
            if (ChangeError.Length > 0)
            {
                await Refresh(cancellationToken).ConfigureAwait(true);
            }
        }
        finally
        {
            IsBusy = false;
            Notify();
        }
    }

    // A device names itself: no control character or line break of its name reaches the page.
    private static string OneLine(string text) => string.Join(' ', new string([.. text.Select(c => char.IsControl(c) ? ' ' : c)]).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private void Notify() => OnChanged(string.Empty);
}
