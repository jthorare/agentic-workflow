using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Testing.Recheck;

/// <summary>In-memory <see cref="IReadinessDecisions"/>: appends once per input digest.</summary>
public sealed class FakeReadinessDecisions : IReadinessDecisions
{
    private readonly List<ReadinessDecision> _records = [];

    /// <summary>Gets every decision appended.</summary>
    public IReadOnlyList<ReadinessDecision> Records => _records;

    /// <summary>Gets or sets a value indicating whether every append fails with SND-READY-004.</summary>
    public bool Broken { get; set; }

    /// <inheritdoc/>
    public ValueTask<Result<bool>> Append(ReadinessDecision decision, CancellationToken cancellationToken)
    {
        if (Broken)
        {
            return ValueTask.FromResult(Results.Failure<bool>(SindriErrors.ReadyRecordFailed.With("disk full")));
        }

        if (_records.Exists(r => string.Equals(r.InputDigest, decision.InputDigest, StringComparison.Ordinal)))
        {
            return ValueTask.FromResult(Results.Success(value: false));
        }

        _records.Add(decision);
        return ValueTask.FromResult(Results.Success(value: true));
    }
}
