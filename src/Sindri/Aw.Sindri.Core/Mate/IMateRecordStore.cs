using Aw.Kernel;

namespace Aw.Sindri.Core.Mate;

/// <summary>Keeps the <see cref="MateRecord"/> across control plane restarts (issue 5966), one per home.</summary>
public interface IMateRecordStore
{
    /// <summary>The saved record.</summary>
    /// <returns>Null when this home never had a Mate; an error when the record can't be read.</returns>
    public Result<MateRecord?> Load();

    /// <summary>Replaces the saved record atomically.</summary>
    /// <param name="record">The record.</param>
    /// <returns>Success, or why it was not saved.</returns>
    public Result<Unit> Save(MateRecord record);
}
