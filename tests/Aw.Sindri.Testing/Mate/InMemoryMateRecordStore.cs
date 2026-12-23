using Aw.Kernel;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Testing.Mate;

/// <summary>The in-memory Mate record: what was saved last, and how often.</summary>
public sealed class InMemoryMateRecordStore : IMateRecordStore
{
    /// <summary>The record as saved last, or as a test set it.</summary>
    public MateRecord? Record { get; set; }

    /// <summary>How many saves ran.</summary>
    public int Saves { get; private set; }

    /// <inheritdoc />
    public Result<MateRecord?> Load() => Results.Success(Record);

    /// <inheritdoc />
    public Result<Unit> Save(MateRecord record)
    {
        Record = record;
        Saves++;
        return Unit.Value;
    }
}
