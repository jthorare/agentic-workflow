using System.Security.Cryptography;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Http;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Sindri;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// Keeps the computers in step with the switch. A computer hears of it only while the phone is connected to it: at each connect it gets the address as it is
/// then, so a changed one gets there, and one that holds an address while the switch is off is told to forget it.
/// </summary>
internal sealed class NoticeSender(PhonePorts ports, PhoneBook book, LinkSession session)
{
    private static readonly TimeSpan _apple = TimeSpan.FromSeconds(15);
    private readonly HashSet<ComputerId> _up = [];
    private readonly Dictionary<ComputerId, NoticeFault> _faults = [];

    /// <summary>Gets or sets who is told that what a computer holds may have changed.</summary>
    internal Action? Listener { get; set; }

    /// <summary>Gets a value indicating whether the person turned notifications on.</summary>
    internal bool IsOn => book.Data.Notices;

    /// <summary>Gets what ends when every call made so far has.</summary>
    internal Task Settled { get; private set; } = Task.CompletedTask;

    /// <summary>Tells why a computer isn't in step, or null.</summary>
    /// <param name="id">Which computer.</param>
    /// <returns>The fault.</returns>
    internal NoticeFault? FaultOf(ComputerId id) => _faults.TryGetValue(id, out var fault) ? fault : null;

    /// <summary>Tells what the phone allows now.</summary>
    /// <returns>The permission.</returns>
    internal Task<NoticePermission> Permission() => ports.Notices.Permission();

    /// <summary>The person turned the switch on: the phone asks, and only a yes turns it on.</summary>
    /// <returns>The permission after the answer.</returns>
    internal async Task<NoticePermission> TurnOn()
    {
        var permission = await ports.Notices.Ask().ConfigureAwait(true);
        if (permission == NoticePermission.Allowed)
        {
            book.SetNotices(on: true);
            await TellAll().ConfigureAwait(true);
        }

        return permission;
    }

    /// <summary>The person turned the switch off.</summary>
    /// <returns>Ends when the connected computer was told.</returns>
    internal Task TurnOff()
    {
        book.SetNotices(on: false);
        _faults.Clear();
        return TellAll();
    }

    /// <summary>Tells every connected computer again.</summary>
    /// <returns>Ends when they answered.</returns>
    internal Task TellAll()
    {
        foreach (var id in _up)
        {
            _ = Queue(id, forget: false);
        }

        return Settled;
    }

    /// <summary>A link moved. A computer that has just connected is told.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="phase">Where its link stands.</param>
    internal void Follow(ComputerId id, LinkPhase phase)
    {
        if (phase != LinkPhase.Connected)
        {
            _ = _up.Remove(id);
        }
        else if (_up.Add(id))
        {
            _ = Queue(id, forget: false);
        }
    }

    /// <summary>The computer leaves the list: it is told to forget the address, when it can be reached.</summary>
    /// <param name="id">Which computer.</param>
    /// <returns>Ends when it answered, or at once when it isn't connected.</returns>
    internal Task Forget(ComputerId id) => Queue(id, forget: true);

    // One call after another, so that a late "here it is" can't follow a "forget it".
    private Task Queue(ComputerId id, bool forget) => Settled = After(Settled, id, forget);

    private async Task After(Task before, ComputerId id, bool forget)
    {
        // why: what failed before was thrown to whoever waited for it then; kept, it would stop every later call
        await before.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        await Tell(id, forget).ConfigureAwait(true);
    }

    // What is wanted is read here, when the call's turn has come.
    private async Task Tell(ComputerId id, bool forget)
    {
        var on = IsOn && !forget;
        if (book.Find(id) is not { } saved || (!on && !saved.HasAddress) || session.StateOf(id) is not { Phase: LinkPhase.Connected, LocalPort: { } port })
        {
            return;
        }

        var address = on ? await Address().ConfigureAwait(true) : null;
        if (on && address is null)
        {
            _faults[id] = NoticeFault.NoAddress;
        }
        else
        {
            await Send(id, RemoteSindri.Address(port), address).ConfigureAwait(true);
        }

        Listener?.Invoke();
    }

    private async Task Send(ComputerId id, Uri forward, PushAddress? address)
    {
        DeviceCredential? credential;
        try
        {
            credential = (await ports.Link.Secrets.Load(id, CancellationToken.None).ConfigureAwait(true)).Credential;
        }
        catch (CryptographicException)
        {
            credential = null;
        }

        if (credential is null)
        {
            _faults[id] = NoticeFault.Failed;
            return;
        }

        // Saved before the call: an answer that gets lost must not leave an address that nobody takes back.
        if (address is not null)
        {
            book.NoteAddress(id, held: true);
        }

        var answer = await PushCalls.Send(ports.Sindri ?? RemoteSindri.Shared, forward, credential, address, ports.Clock).ConfigureAwait(true);
        if (answer == PushAnswer.NoRoute || (answer == PushAnswer.Done && address is null))
        {
            book.NoteAddress(id, held: false);
        }

        if (answer == PushAnswer.Done)
        {
            _ = _faults.Remove(id);
        }
        else
        {
            _faults[id] = answer == PushAnswer.NoRoute ? NoticeFault.Outdated : NoticeFault.Failed;
        }
    }

    private async Task<PushAddress?> Address()
    {
        using var late = new CancellationTokenSource(_apple, ports.Clock);
        try
        {
            return await ports.Notices.Address(late.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }
}
