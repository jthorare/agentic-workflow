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

    /// <summary>When set, every load answers this error, like a record file that can't be read.</summary>
    public Error? LoadFails { get; set; }

    /// <summary>When set, a save returns this error and leaves the last record intact.</summary>
    public Error? SaveFails { get; set; }

    /// <inheritdoc />
    public Result<MateRecord?> Load() => LoadFails is { } error ? error : Results.Success(Record);

    /// <inheritdoc />
    public Result<Unit> Save(MateRecord record)
    {
        if (SaveFails is { } error)
        {
            return error;
        }

        Record = record;
        Saves++;
        return Unit.Value;
    }
}
