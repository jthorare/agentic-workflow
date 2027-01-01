using System.Globalization;
using Aw.Sindri.Core.PhonePush;

namespace Aw.Sindri.Testing.PhonePush;

/// <summary>An <see cref="IPhonePush"/> that sends nothing: it keeps the notes, and answers <see cref="PushResult.Gone"/> for an address the test says is gone.</summary>
public sealed class FakePhonePush : IPhonePush
{
    private readonly Dictionary<PushAddress, DateTimeOffset?> _gone = [];

    private readonly List<string> _events = [];

    private readonly List<(PushAddress Address, PushNote Note)> _sent = [];

    /// <summary>Gets what was sent, in order.</summary>
    public IReadOnlyList<(PushAddress Address, PushNote Note)> Sent => _sent;

    /// <summary>Gets each send that started and each that was cancelled, as "send 5" and "cancelled 5", in order.</summary>
    public IReadOnlyList<string> Events => _events;

    /// <summary>Gets or sets a value indicating whether the next send stays open until it is cancelled.</summary>
    public bool HoldsNext { get; set; }

    /// <summary>Gets or sets a value indicating whether the next send breaks.</summary>
    public bool ThrowsNext { get; set; }

    /// <summary>Gets the addresses the last <see cref="Keep"/> named; null before the first.</summary>
    public IReadOnlyCollection<PushAddress>? Kept { get; private set; }

    /// <inheritdoc/>
    public bool CanSend() => true;

    /// <inheritdoc/>
    public void Keep(IReadOnlyCollection<PushAddress> addresses) => Kept = [.. addresses];

    /// <summary>Says that Apple no longer knows this address.</summary>
    /// <param name="address">The address.</param>
    /// <param name="since">When Apple found it dead; null when Apple doesn't say.</param>
    public void Forgotten(PushAddress address, DateTimeOffset? since = null) => _gone[address] = since;

    /// <inheritdoc/>
    public async ValueTask<PushOutcome> Send(PushAddress address, PushNote note, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(note);
        if (_gone.TryGetValue(address, out var since))
        {
            return new PushOutcome(PushResult.Gone, GoneSince: since);
        }

        var number = note.Waiting.ToString(CultureInfo.InvariantCulture);
        _events.Add("send " + number);
        if (ThrowsNext)
        {
            ThrowsNext = false;
            throw new InvalidOperationException("the send broke");
        }

        if (HoldsNext)
        {
            HoldsNext = false;
            try
            {
                await new TaskCompletionSource().Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                _events.Add("cancelled " + number);
                throw;
            }
        }

        _sent.Add((address, note));
        return new PushOutcome(PushResult.Sent);
    }
}
