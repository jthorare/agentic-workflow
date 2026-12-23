using Aw.Kernel;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Infrastructure.Mate;

/// <summary>The receipts in one owner-only JSON file.</summary>
/// <param name="path">The file.</param>
internal sealed class FileMateReceiptStore(string path) : IMateReceiptStore
{
    public Result<MateReceipts> Load() => throw new NotSupportedException(path);

    public Result<Unit> Save(MateReceipts receipts) => throw new NotSupportedException(path);
}
