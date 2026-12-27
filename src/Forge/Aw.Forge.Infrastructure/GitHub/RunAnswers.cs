namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>A yes or no per check run that can't change any more, for the newest <paramref name="bound"/> runs asked about. A check run's id is unique on its host, and one adapter serves one host.</summary>
/// <param name="bound">How many answers are kept; the oldest goes first.</param>
internal sealed class RunAnswers(int bound)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<long, bool> _answers = [];
    private readonly Queue<long> _order = new();

    /// <summary>The kept answer.</summary>
    /// <param name="run">The check run's id.</param>
    /// <returns>The answer, or null when none is kept.</returns>
    internal bool? Of(long run)
    {
        lock (_gate)
        {
            return _answers.TryGetValue(run, out var answer) ? answer : null;
        }
    }

    /// <summary>Keeps an answer.</summary>
    /// <param name="run">The check run's id.</param>
    /// <param name="answer">Its answer.</param>
    internal void Keep(long run, bool answer)
    {
        lock (_gate)
        {
            if (!_answers.TryAdd(run, answer))
            {
                return;
            }

            _order.Enqueue(run);
            if (_order.Count > bound)
            {
                _ = _answers.Remove(_order.Dequeue());
            }
        }
    }
}
