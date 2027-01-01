using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The queue of a card (issue 6030): no message is lost or sent twice, and one is on its way at a time.</summary>
[Lane(TestLane.Integration)]
public sealed class CardWakeTests : IDisposable
{
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");
    private readonly TempHome _home = new();
    private readonly LedgerDatabase _database;
    private readonly SqliteCardWakes _queue;

    public CardWakeTests()
    {
        _database = new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), new FakeTimeProvider(KnownInstants.Epoch));
        _queue = new SqliteCardWakes(_database);
    }

    public void Dispose()
    {
        _database.Dispose();
        _home.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_request_sent_again_keeps_one_message_and_a_changed_one_is_refused()
    {
        _ = await Add("r1");

        Assert.True((await Add("r1")).Value.Known);
        Assert.Equal("SND-WAKE-005", (await Add("r1", hash: "other")).Error.Code);
        Assert.Equal("r1", (await Take())!.Request);
        Assert.Null(await Take());
    }

    // why: after a restart the first card that asks for a free agent slot is the first in the queue
    [Fact]
    public async Task The_waiting_cards_come_in_the_order_their_messages_were_kept()
    {
        foreach (var (card, request) in new[] { ("crd-9", "r1"), ("crd-2", "r2"), ("crd-5", "r3"), ("crd-9", "r4") })
        {
            _ = await _queue.Add(new NewCardWake(BoardCardId.From(card), request, "h", "{}", "column"), Token);
        }

        BoardCardId[] kept = [BoardCardId.From("crd-9"), BoardCardId.From("crd-2"), BoardCardId.From("crd-5")];
        Assert.Equal(kept, (await _queue.WaitingCards(Token)).Value);
    }

    [Fact]
    public async Task One_event_key_keeps_one_message_per_card()
    {
        _ = await Add("r1", key: "ci_failed:abc");

        var again = (await Add("r2", key: "ci_failed:abc")).Value;

        Assert.True(again.Known);
        Assert.Equal("r1", again.Wake.Request);
        Assert.False((await _queue.Add(new NewCardWake(BoardCardId.From("crd-2"), "r3", "h", "{}", "pr-event", "ci_failed:abc"), Token)).Value.Known);
    }

    [Fact]
    public async Task Messages_go_in_order_and_one_at_a_time()
    {
        _ = await Add("r1");
        _ = await Add("r2");

        Assert.Equal("r1", (await Take())!.Request);
        Assert.Null(await Take());
        _ = await _queue.Settle("r1", proven: true, Token);
        Assert.Equal("r2", (await Take())!.Request);
    }

    [Fact]
    public async Task An_uncertain_message_blocks_the_card_until_a_person_releases_it_and_is_never_sent_again()
    {
        _ = await Add("r1");
        _ = await Add("r2");
        _ = await Take();
        Assert.Equal(1, (await _queue.Restarted(Token)).Value);

        Assert.Null(await Take());
        Assert.Equal("SND-WAKE-008", (await Add("r3")).Error.Code);
        Assert.False((await _queue.Release(BoardCardId.From("crd-2"), "r1", Token)).Value);
        Assert.True((await _queue.Release(_card, "r1", Token)).Value);
        Assert.True((await _queue.Release(_card, "r1", Token)).Value);
        Assert.Equal("r2", (await Take())!.Request);
    }

    [Fact]
    public async Task While_a_question_is_open_only_the_owners_message_goes_and_a_refused_one_waits_again()
    {
        _ = await Add("r1", source: "pr-event");
        _ = await Add("r2", source: "phone");

        Assert.Equal("r2", (await Take(ownerOnly: true))!.Request);
        _ = await _queue.Requeue("r2", Token);
        Assert.Equal("r1", (await Take())!.Request);
    }

    [Fact]
    public async Task A_waiting_message_can_be_taken_back_and_a_sent_one_cannot()
    {
        _ = await Add("r1");
        _ = await Add("r2");
        _ = await Take();

        Assert.Equal("SND-WAKE-013", (await _queue.Cancel("r1", Token)).Error.Code);
        Assert.Equal(CardWakeState.Cancelled, (await _queue.Cancel("r2", Token)).Value.State);
        Assert.Equal(CardWakeState.Cancelled, (await _queue.Cancel("r2", Token)).Value.State);
        Assert.Equal("SND-WAKE-014", (await _queue.Cancel("r9", Token)).Error.Code);
    }

    [Fact]
    public async Task A_message_that_Sindri_gives_up_keeps_why_and_one_that_a_person_takes_back_does_not()
    {
        _ = await Add("r1");
        _ = await Add("r2");

        _ = await _queue.Drop("r1", "The agent ended three times.", Token);
        _ = await _queue.Cancel("r2", Token);

        var (dropped, taken) = ((await _queue.Find("r1", Token)).Value, (await _queue.Find("r2", Token)).Value);
        Assert.Equal((CardWakeState.Cancelled, "The agent ended three times."), (dropped?.State, dropped?.Dropped));
        Assert.Equal((CardWakeState.Cancelled, null), (taken?.State, taken?.Dropped));
    }

    [Theory]
    [InlineData(32, 2)]
    [InlineData(1, 1_048_575)]
    public async Task A_full_queue_refuses_the_next_message(int messages, int bytes)
    {
        for (var i = 0; i < messages; i++)
        {
            Assert.True((await Add("r" + i.ToString(CultureInfo.InvariantCulture), payload: new string('x', bytes))).IsSuccess);
        }

        Assert.Equal("SND-WAKE-006", (await Add("one-more", payload: "xx")).Error.Code);
    }

    [Fact]
    public async Task The_uncertain_messages_of_all_cards_come_oldest_first_and_a_card_has_one_at_most()
    {
        var other = BoardCardId.From("crd-2");
        _ = await _queue.Add(new NewCardWake(other, "r1", "h", "{}", "owner"), Token);
        _ = await Add("r2");
        _ = await Add("r3");
        _ = await Take();
        _ = await _queue.Take(other, ownerOnly: false, Token);
        _ = await _queue.Settle("r2", proven: false, Token);
        _ = await _queue.Settle("r1", proven: false, Token);

        var uncertain = (await _queue.Uncertain(Token)).Value;

        Assert.Equal("r1 r2", string.Join(' ', uncertain.Select(static w => w.Request)));
        Assert.Null(await Take());   // nothing more is sent beside it, so no card gets a second one
    }

    private ValueTask<Result<CardWakeAdded>> Add(string request, string hash = "h", string payload = "{}", string? key = null, string source = "owner") =>
        _queue.Add(new NewCardWake(_card, request, hash, payload, source, key), Token);

    private async Task<CardWake?> Take(bool ownerOnly = false) => (await _queue.Take(_card, ownerOnly, Token)).Value;
}
