using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Testing.Records;

/// <summary>The in-memory <see cref="ILinearProjectUpdateStore"/>: one row per update id behind a lock, read newest first. It passes <see cref="LinearProjectUpdateStoreContract{TStore}"/>.</summary>
public sealed class FakeLinearProjectUpdateStore : ILinearProjectUpdateStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<ExternalId, LinearProjectUpdateRow> _updates = [];
    private int _puts;

    /// <summary>An error every put fails with; null: puts work.</summary>
    public Error? PutFails { get; set; }

    /// <summary>How many times an update was put.</summary>
    public int Puts => Volatile.Read(ref _puts);

    /// <inheritdoc />
    public ValueTask<Result<Unit>> Put(LinearProjectUpdateRow update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        if (PutFails is { } failure)
        {
            return ValueTask.FromResult<Result<Unit>>(failure);
        }

        lock (_gate)
        {
            _updates[update.Id] = update;
        }

        _ = Interlocked.Increment(ref _puts);
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<LinearProjectUpdateRow>>> ForProject(ExternalId projectId, int limit, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            // the order the real store reads in: newest first, then by id
            IReadOnlyList<LinearProjectUpdateRow> rows = [.. _updates.Values.Where(u => u.ProjectId == projectId)
                .OrderByDescending(static u => u.CreatedAt).ThenBy(static u => u.Id.Value, StringComparer.Ordinal).Take(limit)];
            return ValueTask.FromResult(Results.Success(rows));
        }
    }
}
