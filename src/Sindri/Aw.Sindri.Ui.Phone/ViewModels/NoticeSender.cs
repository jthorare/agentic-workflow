using System.Security.Cryptography;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Http;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Sindri;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// Keeps the computers in step with their switches. A computer hears of its switch only while the phone is connected to it: at each connect it gets the address as
/// it is then, so a changed one gets there, and one that may hold an address while its switch is off is told to forget it.
/// </summary>
internal sealed class NoticeSender(PhonePorts ports, PhoneBook book, LinkSession session)
{
    private static readonly TimeSpan _apple = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan _leaving = TimeSpan.FromSeconds(5);
    private readonly HashSet<ComputerId> _up = [];
    private readonly Dictionary<ComputerId, NoticeFault> _faults = [];

    // The removal that turned a switch off, which alone may turn it back on. A tap takes the mark away, and a newer removal puts its own in its place.
    private readonly Dictionary<ComputerId, object> _offBy = [];

    /// <summary>Gets or sets who is told that a switch, or what a computer holds, may have changed.</summary>
    internal Action? Listener { get; set; }

    /// <summary>Gets a value indicating whether the phone didn't allow notifications when it was last asked.</summary>
    internal bool IsRefused { get; private set; }

    /// <summary>Gets a value indicating whether a connected computer didn't get what its switch says.</summary>
    internal bool CanTryAgain => _faults.Keys.Any(_up.Contains);

    /// <summary>Gets what ends when every call made so far has.</summary>
    internal Task Settled { get; private set; } = Task.CompletedTask;

    /// <summary>Tells why a computer isn't in step, or null.</summary>
    /// <param name="id">Which computer.</param>
    /// <returns>The fault.</returns>
    internal NoticeFault? FaultOf(ComputerId id) => _faults.TryGetValue(id, out var fault) ? fault : null;

    /// <summary>Asks the phone what it allows now, without a question to the person. Once it allows what it refused, the connected computers are told.</summary>
    /// <returns>Ends when the phone answered.</returns>
    internal async Task Check()
    {
        var was = IsRefused;
        await ReadPermission().ConfigureAwait(true);
        if (was && !IsRefused)
        {
            _ = TellAll();
        }
    }

    /// <summary>The person moved a computer's switch. It is saved at once; a yes from the phone is needed before anything is sent.</summary>
    /// <param name="id">Which computer.</param>
    /// <returns>Ends when the phone answered; what goes to the computer ends with <see cref="Settled"/>.</returns>
    internal async Task Toggle(ComputerId id)
    {
        if (book.Find(id) is not { } saved)
        {
            return;
        }

        var on = !saved.WantsNotices;
        book.NoteWanted(id, on);
        _ = _offBy.Remove(id);
        _ = _faults.Remove(id);
        Listener?.Invoke();
        if (on)
        {
            IsRefused = await ports.Notices.Ask().ConfigureAwait(true) == NoticeConsent.Denied;
        }

        _ = Queue(id);
        Listener?.Invoke();
    }

    /// <summary>Tells every connected computer again.</summary>
    /// <returns>Ends when they answered.</returns>
    internal Task TellAll()
    {
        foreach (var id in _up)
        {
            _ = Queue(id);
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
            _ = Queue(id);
        }
    }

    /// <summary>
    /// The computer is to leave the list: its switch goes off and it is told to forget the address. It waits a few seconds, not for every call before it.
    /// </summary>
    /// <param name="id">Which computer.</param>
    /// <param name="removal">Stands for the removal; give it to <see cref="Restore"/>.</param>
    /// <returns>False when it is connected and may still hold the address.</returns>
    internal async Task<bool> Forget(ComputerId id, object removal)
    {
        // A mark that is there says that an earlier removal turned it off, and the person has not touched it since.
        if (book.Find(id)?.WantsNotices == true || _offBy.ContainsKey(id))
        {
            _offBy[id] = removal;
        }

        book.NoteWanted(id, wanted: false);
        try
        {
            await Queue(id).WaitAsync(_leaving, ports.Clock).ConfigureAwait(true);
        }
        catch (TimeoutException)
        {
            // The answer below says what is known by now.
        }

        return session.StateOf(id).Phase != LinkPhase.Connected || book.Find(id)?.MayHoldAddress != true;
    }

    /// <summary>The computer stays after all: a switch that this removal turned off goes back on.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="removal">What <see cref="Forget"/> was given.</param>
    internal void Restore(ComputerId id, object removal)
    {
        if (!_offBy.TryGetValue(id, out var by) || by != removal)
        {
            return;
        }

        _ = _offBy.Remove(id);
        book.NoteWanted(id, wanted: true);
        _ = Queue(id);
        Listener?.Invoke();
    }

    /// <summary>The computer left the list.</summary>
    /// <param name="id">Which computer.</param>
    internal void Gone(ComputerId id) => _ = _offBy.Remove(id);

    // One call after another, so that a late "here it is" can't follow a "forget it".
    private Task Queue(ComputerId id) => Settled = After(Settled, id);

    private async Task After(Task before, ComputerId id)
    {
        // why: what failed before was thrown to whoever waited for it then; kept, it would stop every later call
        await before.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        await Tell(id).ConfigureAwait(true);
    }

    // What is wanted is read here, when the call's turn has come.
    private async Task Tell(ComputerId id)
    {
        if (book.Find(id) is not { } saved || session.StateOf(id) is not { Phase: LinkPhase.Connected, LocalPort: { } port })
        {
            return;
        }

        if (saved.WantsNotices)
        {
            await Give(id, RemoteSindri.Address(port)).ConfigureAwait(true);
        }
        else if (saved.MayHoldAddress)
        {
            await Send(id, RemoteSindri.Address(port), address: null).ConfigureAwait(true);
        }
        else
        {
            _ = _faults.Remove(id);
        }

        Listener?.Invoke();
    }

    private async Task Give(ComputerId id, Uri forward)
    {
        await ReadPermission().ConfigureAwait(true);
        if (IsRefused)
        {
            return;
        }

        if (await Address().ConfigureAwait(true) is { } address)
        {
            await Send(id, forward, address).ConfigureAwait(true);
        }
        else
        {
            _faults[id] = NoticeFault.NoAddress;
        }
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
            book.NoteAddressGoes(id);
        }

        var kinds = book.Data.Notices;
        var give = address is null ? null
            : new PushAddressAsk(address.Token, address.Environment, new PushCategoriesWire(kinds.NeedsYou, kinds.PrReady, kinds.MateUpdate));
        var answer = await PushCalls.Send(ports.Sindri ?? RemoteSindri.Shared, forward, credential, give, ports.Clock).ConfigureAwait(true);
        Note(id, answer, given: address is not null);
    }

    private void Note(ComputerId id, PushAnswer answer, bool given)
    {
        var done = answer is PushAnswer.Done or PushAnswer.NoKey;
        if (answer == PushAnswer.NoRoute || (done && !given))
        {
            book.NoteAddressGone(id);
        }
        else
        {
            book.NoteAddressConfirmed(id, done, lacksKey: answer == PushAnswer.NoKey);
        }

        // A Sindri without the route holds nothing, so there is nothing to take back from it.
        if (done || (answer == PushAnswer.NoRoute && !given))
        {
            _ = _faults.Remove(id);
        }
        else
        {
            _faults[id] = answer == PushAnswer.NoRoute ? NoticeFault.Outdated : NoticeFault.Failed;
        }
    }

    private async Task ReadPermission() => IsRefused = await ports.Notices.Permission().ConfigureAwait(true) == NoticeConsent.Denied;

    /// <summary>The person chose other alerts. Connected computers hear it now, the others at their next connect.</summary>
    /// <param name="kinds">The alerts.</param>
    /// <returns>Ends when the connected ones answered.</returns>
    internal Task Choose(NoticeKinds kinds)
    {
        book.NoteKinds(kinds);
        Listener?.Invoke();
        return TellAll();
    }

    private async Task<PushAddress?> Address()
    {
        var asked = ports.Notices.Address(CancellationToken.None);
        try
        {
            return await asked.WaitAsync(_apple, ports.Clock).ConfigureAwait(true);
        }
        catch (TimeoutException)
        {
            _ = Late(asked);
            return null;
        }
    }

    // Apple answered after the wait: the computers are told with what it gave.
    private async Task Late(Task<PushAddress?> asked)
    {
        if (await asked.ConfigureAwait(true) is not null)
        {
            await TellAll().ConfigureAwait(true);
        }
    }
}
