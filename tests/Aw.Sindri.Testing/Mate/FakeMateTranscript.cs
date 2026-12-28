using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Testing.Mate;

/// <summary>A Mate transcript in memory, per agent session.</summary>
public sealed class FakeMateTranscript : IMateTranscript
{
    /// <summary>The lines of each agent session.</summary>
    public IDictionary<string, IReadOnlyList<MateLine>> Lines { get; } = new Dictionary<string, IReadOnlyList<MateLine>>(StringComparer.Ordinal);

    /// <summary>The agent whose transcript the lines come from, when a test says one.</summary>
    public string? Provider { get; set; }

    /// <summary>The reads: the session and the place asked for.</summary>
    public IList<(string Session, long? After)> Reads { get; } = [];

    /// <summary>The reads of older lines: the session and the place asked before.</summary>
    public IList<(string Session, long Before)> EarlierReads { get; } = [];

    /// <inheritdoc/>
    public ValueTask<MateTranscript?> ReadBefore(string agentSession, long before, int most, CancellationToken cancellationToken)
    {
        EarlierReads.Add((agentSession, before));
        if (!Lines.TryGetValue(agentSession, out var lines) || !lines.Any(l => l.Seq == before))
        {
            return ValueTask.FromResult<MateTranscript?>(null);
        }

        var older = lines.Where(l => l.Seq < before).ToList();
        var page = older.TakeLast(most).ToList();
        return ValueTask.FromResult<MateTranscript?>(new MateTranscript(page, Earlier: older.Count > most, More: false) { Before = older.Count > most ? page[0].Seq : null, Provider = Provider });
    }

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
            return ValueTask.FromResult<MateTranscript?>(new MateTranscript([.. lines.TakeLast(most)], Earlier: lines.Count > most, More: false) { Provider = Provider });
        }

        var newer = lines.Where(l => l.Seq > place).ToList();
        return ValueTask.FromResult<MateTranscript?>(new MateTranscript([.. newer.Take(most)], Earlier: false, More: newer.Count > most));
    }
}
