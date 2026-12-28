using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Testing.Mate;

/// <summary>The receipts in memory. Kept honest by <see cref="MateReceiptStoreContract"/>.</summary>
public sealed class InMemoryMateReceiptStore : ISessionReceiptStore
{
    /// <summary>True: a save fails like a full disk.</summary>
    public bool Full { get; set; }

    /// <summary>What is saved.</summary>
    public MateReceipts Saved { get; private set; } = MateReceipts.None;

    /// <inheritdoc/>
    public Result<MateReceipts> Load() => Saved;

    /// <inheritdoc/>
    public Result<Unit> Save(MateReceipts receipts)
    {
        if (Full)
        {
            return SindriErrors.MateReceiptsInvalid.With("fake: the disk is full");
        }

        Saved = receipts;
        return Unit.Value;
    }
}
