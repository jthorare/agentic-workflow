namespace Aw.Sindri.Core.Home;

/// <summary>One place decisions come from (issue 5250): a source reads its own current list and says which decisions it shows. It writes nothing.</summary>
public interface IHomeDecisionSource
{
    /// <summary>The source's name, as its health row and its surfaces carry it.</summary>
    public string Name { get; }

    /// <summary>Reads the source once.</summary>
    /// <param name="held">The decisions Home shows as not answered that this source reported before: the ones it can say are answered (<see cref="HomeSighting.AnsweredOf"/>).</param>
    /// <param name="now">When the pass started.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>How the read went and, for a good read, every decision the source shows now and each held one it knows is answered.</returns>
    public ValueTask<HomeSourceResult> Read(IReadOnlyList<HomeRow> held, DateTimeOffset now, CancellationToken cancellationToken);
}
