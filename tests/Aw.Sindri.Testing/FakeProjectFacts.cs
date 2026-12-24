using Aw.Kernel;
using Aw.Sindri.Core.Projects.Facts;

namespace Aw.Sindri.Testing;

/// <summary>The in-memory <see cref="IProjectFacts"/>: a fixed snapshot, freshness and project updates, or an error for any; records the attached keys each read asked for and the keys each updates read asked for.</summary>
public sealed class FakeProjectFacts : IProjectFacts
{
    private Result<ProjectFactsSnapshot> _snapshot = new ProjectFactsSnapshot(Owner: null, [], [], [], FirstReadDone: true);
    private Result<IReadOnlyList<ProjectSourceFreshness>> _freshness = Results.Success<IReadOnlyList<ProjectSourceFreshness>>([]);
    private Result<IReadOnlyList<ProjectUpdate>> _updates = Results.Success<IReadOnlyList<ProjectUpdate>>([]);

    private readonly List<IReadOnlyList<string>> _asked = [];
    private readonly List<string> _updatesAsked = [];

    /// <summary>The attached keys each read asked for, in order.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Asked => _asked;

    /// <summary>The Linear key each updates read asked for, in order.</summary>
    public IReadOnlyList<string> UpdatesAsked => _updatesAsked;

    /// <summary>Answers every read with <paramref name="snapshot"/>.</summary>
    /// <param name="snapshot">The facts.</param>
    /// <returns>The same instance.</returns>
    public FakeProjectFacts With(ProjectFactsSnapshot snapshot)
    {
        _snapshot = snapshot;
        return this;
    }

    /// <summary>Fails every read with <paramref name="error"/>.</summary>
    /// <param name="error">The error.</param>
    /// <returns>The same instance.</returns>
    public FakeProjectFacts Failing(Error error)
    {
        _snapshot = error;
        _freshness = error;
        _updates = error;
        return this;
    }

    /// <summary>Answers the freshness read with <paramref name="rows"/>.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The same instance.</returns>
    public FakeProjectFacts WithFreshness(params ProjectSourceFreshness[] rows)
    {
        _freshness = Results.Success<IReadOnlyList<ProjectSourceFreshness>>(rows);
        return this;
    }

    /// <summary>Answers every updates read with <paramref name="updates"/>, in the order given (the real port reads newest first; giving another order checks that a caller doesn't lean on it).</summary>
    /// <param name="updates">The updates.</param>
    /// <returns>The same instance.</returns>
    public FakeProjectFacts WithUpdates(params ProjectUpdate[] updates)
    {
        _updates = Results.Success<IReadOnlyList<ProjectUpdate>>(updates);
        return this;
    }

    /// <summary>Fails only the updates read with <paramref name="error"/>, as when Context's project update store can't be read; the snapshot and freshness reads keep their answers.</summary>
    /// <param name="error">The error.</param>
    /// <returns>The same instance.</returns>
    public FakeProjectFacts FailingUpdates(Error error)
    {
        _updates = error;
        return this;
    }

    /// <inheritdoc/>
    public ValueTask<Result<ProjectFactsSnapshot>> Read(IReadOnlyList<string> attached, CancellationToken cancellationToken)
    {
        _asked.Add(attached);
        return ValueTask.FromResult(_snapshot);
    }

    /// <inheritdoc/>
    public ValueTask<Result<IReadOnlyList<ProjectSourceFreshness>>> Freshness(CancellationToken cancellationToken) => ValueTask.FromResult(_freshness);

    /// <inheritdoc/>
    public ValueTask<Result<IReadOnlyList<ProjectUpdate>>> Updates(string linearKey, CancellationToken cancellationToken)
    {
        _updatesAsked.Add(linearKey);
        return ValueTask.FromResult(_updates);
    }
}
