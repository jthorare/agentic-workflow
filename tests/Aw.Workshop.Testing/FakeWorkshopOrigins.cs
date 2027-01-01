using Aw.Workshop.Core;

namespace Aw.Workshop.Testing;

/// <summary>An in-memory origin table keyed by checkout.</summary>
public sealed class FakeWorkshopOrigins : IWorkshopOrigins
{
    private readonly Dictionary<string, WorkshopOrigin> _values = new(StringComparer.Ordinal);

    public void Set(string worktree, WorkshopOrigin origin) => _values[worktree] = origin;

    public ValueTask<WorkshopOrigin> Of(WorkshopTarget target, CancellationToken cancellationToken) =>
        ValueTask.FromResult(_values.GetValueOrDefault(target.Worktree) ?? new WorkshopOrigin(Commit: null, Doubt: "Unknown checkout"));
}
