using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>A fixed number of receipts is kept, and an id whose receipt went is known as too old (issue 5668).</summary>
[Lane(TestLane.Unit)]
public sealed class MateReceiptsTests
{
    [Fact]
    public void The_oldest_receipts_go_past_the_limit_and_their_ids_are_too_old()
    {
        var receipts = MateReceipts.None;
        for (var i = 0; i < MateReceipts.Most + 3; i++)
        {
            receipts = receipts.With(new MateReceipt(Id(i), "aa", MateSend.Sent));
        }

        Assert.Equal(MateReceipts.Most, receipts.Kept.Count);
        Assert.Equal(Id(2), receipts.Floor);
        Assert.All(Enumerable.Range(0, 3), i => Assert.True(receipts.Find(Id(i)) is null && receipts.IsTooOld(Id(i))));
        Assert.NotNull(receipts.Find(Id(3)));
        Assert.False(receipts.IsTooOld(Id(MateReceipts.Most + 3)));
    }

    // why: a phone with a slow clock sends an id older than all the kept ones
    [Fact]
    public void An_id_older_than_every_kept_one_is_too_old_as_soon_as_its_own_receipt_goes()
    {
        var receipts = MateReceipts.None;
        for (var i = 0; i < MateReceipts.Most; i++)
        {
            receipts = receipts.With(new MateReceipt(Id(i + 10), "aa", MateSend.Sent));
        }

        Assert.False(receipts.IsTooOld(Id(1)));
        receipts = receipts.With(new MateReceipt(Id(1), "aa", Outcome: null));

        Assert.True(receipts.IsTooOld(Id(1)));
        Assert.Equal(MateReceipts.Most, receipts.Kept.Count);
    }

    [Fact]
    public void A_receipt_is_replaced_by_its_id()
    {
        var receipts = MateReceipts.None.With(new MateReceipt(Id(1), "aa", Outcome: null)).With(new MateReceipt(Id(1), "aa", MateSend.Delivered));

        Assert.Equal(MateSend.Delivered, Assert.Single(receipts.Kept).Outcome);
        Assert.Null(receipts.Floor);
    }

    [Fact]
    public void The_same_text_has_another_fingerprint_under_another_id() =>
        Assert.NotEqual(MateReceipt.FingerprintOf(Id(1), "yes"), MateReceipt.FingerprintOf(Id(2), "yes"));

    [Theory]
    [InlineData("0193f000-0000-7000-8000-000000000001", true)]
    [InlineData("0193F000-0000-7000-8000-00000000000A", false)]
    [InlineData("0193f000-0000-4000-8000-000000000001", false)]
    [InlineData("0193f00000007000800000000000000a", false)]
    [InlineData("", false)]
    public void A_message_id_is_a_lower_case_uuid_version_7(string value, bool valid) => Assert.Equal(valid, MateMessageId.TryFrom(value, out _));

    private static MateMessageId Id(int time) => MateMessageId.From(string.Create(CultureInfo.InvariantCulture, $"0193f000-{time:x4}-7000-8000-000000000000"));
}
