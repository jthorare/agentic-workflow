using Aw.Kernel;
using Aw.Sindri.Core.WaitingNotices;

namespace Aw.Sindri.Testing.WaitingNotice;

/// <summary>The told marks in memory.</summary>
public sealed class InMemoryWaitingMarks : IWaitingMarks
{
    private readonly Lock _gate = new();
    private readonly HashSet<string> _told = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public ValueTask<Result<IReadOnlyList<string>>> Claim(IReadOnlyList<string> marks, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(marks);
        lock (_gate)
        {
            string[] fresh = [.. marks.Where(_told.Add)];
            return ValueTask.FromResult<Result<IReadOnlyList<string>>>(fresh);
        }
    }
}
