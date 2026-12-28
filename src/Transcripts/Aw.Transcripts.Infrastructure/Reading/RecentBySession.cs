using System.Diagnostics.CodeAnalysis;

namespace Aw.Transcripts.Infrastructure.Reading;

/// <summary>What is kept for the sessions asked about last, at most <paramref name="most"/> of them. It is not safe for two threads at once.</summary>
/// <param name="most">The most sessions kept; one more drops the one used longest ago.</param>
internal sealed class RecentBySession<T>(int most)
{
    private readonly List<(string Session, T Value)> _kept = [];

    public bool TryGet(string session, [MaybeNullWhen(false)] out T value)
    {
        var at = _kept.FindIndex(k => string.Equals(k.Session, session, StringComparison.Ordinal));
        if (at < 0)
        {
            value = default;
            return false;
        }

        var found = _kept[at];
        _kept.RemoveAt(at);
        _kept.Add(found);
        value = found.Value;
        return true;
    }

    public void Set(string session, T value)
    {
        Remove(session);
        _kept.Add((session, value));
        if (_kept.Count > most)
        {
            _kept.RemoveAt(0);
        }
    }

    public void Remove(string session) => _ = _kept.RemoveAll(k => string.Equals(k.Session, session, StringComparison.Ordinal));
}
