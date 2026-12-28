using Aw.Sindri.Core.PhonePush;

namespace Aw.Sindri.Testing.PhonePush;

/// <summary>An <see cref="IPhonePush"/> that sends nothing: it keeps the notes, and answers <see cref="PushResult.Gone"/> for an address the test says is gone.</summary>
public sealed class FakePhonePush : IPhonePush
{
    private readonly HashSet<PushAddress> _gone = [];

    private readonly List<(PushAddress Address, PushNote Note)> _sent = [];

    /// <summary>Gets what was sent, in order.</summary>
    public IReadOnlyList<(PushAddress Address, PushNote Note)> Sent => _sent;

    /// <summary>Gets the addresses the last <see cref="Keep"/> named; null before the first.</summary>
    public IReadOnlyCollection<PushAddress>? Kept { get; private set; }

    /// <inheritdoc/>
    public void Keep(IReadOnlyCollection<PushAddress> addresses) => Kept = [.. addresses];

    /// <summary>Says that Apple no longer knows this address.</summary>
    /// <param name="address">The address.</param>
    public void Forgotten(PushAddress address) => _ = _gone.Add(address);

    /// <inheritdoc/>
    public ValueTask<PushOutcome> Send(PushAddress address, PushNote note, CancellationToken cancellationToken)
    {
        if (_gone.Contains(address))
        {
            return ValueTask.FromResult(new PushOutcome(PushResult.Gone));
        }

        _sent.Add((address, note));
        return ValueTask.FromResult(new PushOutcome(PushResult.Sent));
    }
}
