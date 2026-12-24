using Aw.Kernel;

namespace Aw.Sindri.Core.Mate;

/// <summary>Keeps the receipts of the messages to the Mate across restarts, one set per home.</summary>
public interface IMateReceiptStore
{
    /// <summary>The saved receipts.</summary>
    /// <returns><see cref="MateReceipts.None"/> when none were ever saved; an error when they can't be read, which never resets them.</returns>
    public Result<MateReceipts> Load();

    /// <summary>Replaces the saved receipts in one step.</summary>
    /// <param name="receipts">The receipts.</param>
    /// <returns>Success, or why they were not saved.</returns>
    public Result<Unit> Save(MateReceipts receipts);
}
