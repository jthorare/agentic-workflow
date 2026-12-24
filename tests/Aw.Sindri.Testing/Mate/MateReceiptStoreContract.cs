using System.Globalization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;
using Xunit;

namespace Aw.Sindri.Testing.Mate;

/// <summary>What every <see cref="IMateReceiptStore"/> does.</summary>
public abstract class MateReceiptStoreContract
{
    private static readonly MateMessageId _one = MateMessageId.From("0193f000-0000-7000-8000-000000000001");
    private static readonly MateMessageId _two = MateMessageId.From("0193f000-0000-7000-8000-000000000002");

    /// <summary>The store; a second call opens the same one again, as a restart does.</summary>
    /// <returns>The store.</returns>
    protected abstract IMateReceiptStore Open();

    /// <summary>A home's first message finds no receipts.</summary>
    [Fact]
    public void Nothing_saved_is_no_receipts()
    {
        var loaded = Open().Load();

        Expect.True(loaded.IsSuccess);
        Expect.True(loaded.Value.Kept.Count == 0 && loaded.Value.Floor is null);
    }

    /// <summary>Every outcome, the missing one and the floor survive a restart.</summary>
    [Fact]
    public void What_is_saved_is_there_after_a_restart()
    {
        MateReceipt[] kept = [new(_two, "aa", Outcome: null), .. Enum.GetValues<MateSend>().Select((outcome, i) => new MateReceipt(MateMessageId.From("0193f000-0000-7000-8000-00000000010" + i.ToString(CultureInfo.InvariantCulture)), "bb", outcome))];

        Expect.True(Open().Save(new MateReceipts(kept, _one)).IsSuccess);
        var loaded = Open().Load();

        Expect.True(loaded.IsSuccess);
        Expect.True(kept.SequenceEqual(loaded.Value.Kept));
        Expect.True(loaded.Value.Floor is { } floor && floor == _one);
    }
}
