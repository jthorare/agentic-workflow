using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Testing.Mate;

/// <summary>A Mate transcript in memory, per agent session.</summary>
public sealed class FakeMateTranscript : IMateTranscript
{
    /// <summary>The lines of each agent session.</summary>
    public IDictionary<string, IReadOnlyList<MateLine>> Lines { get; } = new Dictionary<string, IReadOnlyList<MateLine>>(StringComparer.Ordinal);

    /// <summary>The reads: the session and the place asked for.</summary>
    public IList<(string Session, long? After)> Reads { get; } = [];

    /// <inheritdoc/>
    public ValueTask<MateTranscript?> Read(string agentSession, long? after, int most, CancellationToken cancellationToken)
    {
        Reads.Add((agentSession, after));
        if (!Lines.TryGetValue(agentSession, out var lines))
        {
            return ValueTask.FromResult<MateTranscript?>(null);
        }

        if (after is not { } place)
        {
            return ValueTask.FromResult<MateTranscript?>(new MateTranscript([.. lines.TakeLast(most)], Earlier: lines.Count > most, More: false));
        }

        var newer = lines.Where(l => l.Seq > place).ToList();
        return ValueTask.FromResult<MateTranscript?>(new MateTranscript([.. newer.Take(most)], Earlier: false, More: newer.Count > most));
    }
}
