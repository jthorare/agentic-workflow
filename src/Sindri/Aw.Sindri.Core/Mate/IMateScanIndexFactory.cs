using Aw.Kernel;

namespace Aw.Sindri.Core.Mate;

/// <summary>Opens the scratch store of one scan. The caller holds the home's one watch at a time: opening reclaims what an abandoned scan left.</summary>
public interface IMateScanIndexFactory
{
    /// <summary>A new, empty store; disposing it deletes it.</summary>
    /// <returns>The store, or why it could not be made.</returns>
    public Result<IMateScanIndex> Open();
}
