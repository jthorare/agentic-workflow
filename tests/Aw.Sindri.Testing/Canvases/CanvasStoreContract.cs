using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Canvases;
using Aw.Sindri.Core.Ids;
using Xunit;

namespace Aw.Sindri.Testing.Canvases;

/// <summary>The contract every <see cref="ICanvasStore"/> satisfies (in-memory fake and file-backed store).</summary>
public abstract class CanvasStoreContract
{
    private static readonly BoardId _board = BoardId.From("brd-1");
    private static readonly BoardCardId _cardA = BoardCardId.From("crd-a");
    private static readonly BoardCardId _cardB = BoardCardId.From("crd-b");

    protected abstract ICanvasStore Create();

    [Fact]
    public async Task New_version_replaces_the_page_and_keeps_the_place()
    {
        var store = Create();
        var ids = new SequentialIdGenerator();
        var ct = TestContext.Current.CancellationToken;
        var id = CanvasId.New(ids);

        var v1 = await store.Save(Page(id, _cardA, "Migration plan", new string('a', 64), KnownInstants.Epoch) with { Blocks = [new CanvasBlock("text") { Text = "v1 text" }] }, ct);
        Expect.True(v1.IsSuccess);
        Expect.Equal(1, v1.Value.Version);

        var marked = await store.Mark(id, marked: true, ct);
        Expect.True(marked.IsSuccess);
        Expect.True(marked.Value.Marked);

        var v2 = await store.Save(Page(id, _cardA, "Migration plan updated", new string('b', 64), KnownInstants.Epoch.AddMinutes(5)) with { Blocks = [new CanvasBlock("text") { Text = "v2 text" }] }, ct);
        Expect.True(v2.IsSuccess);
        Expect.Equal(2, v2.Value.Version);
        Expect.True(v2.Value.Marked);

        var read = await store.Get(id, ct);
        Expect.True(read.IsSuccess);
        Expect.True(read.Value is not null);
        Expect.Equal(2, read.Value!.Version);
        Expect.Equal("v2 text", read.Value.Blocks[0].Text);

        var listed = await store.List(_board, _cardA, ct);
        Expect.True(listed.IsSuccess);
        var only = Expect.Only(listed.Value);
        Expect.Equal(id, only.Id);
        Expect.Equal(2, only.Version);
    }

    [Fact]
    public async Task List_orders_marked_pages_first_then_newest_and_filters_by_card()
    {
        var store = Create();
        var ids = new SequentialIdGenerator();
        var ct = TestContext.Current.CancellationToken;
        var oldestMarked = CanvasId.New(ids);
        var newerUnmarked = CanvasId.New(ids);
        var otherCard = CanvasId.New(ids);

        _ = await store.Save(Page(oldestMarked, _cardA, "Pinned", new string('1', 64), KnownInstants.Epoch), ct);
        _ = await store.Mark(oldestMarked, marked: true, ct);
        _ = await store.Save(Page(newerUnmarked, _cardA, "Recent", new string('2', 64), KnownInstants.Epoch.AddHours(1)), ct);
        _ = await store.Save(Page(otherCard, _cardB, "Other", new string('3', 64), KnownInstants.Epoch.AddHours(2)), ct);

        var all = await store.List(_board, card: null, ct);
        Expect.True(all.IsSuccess);
        Expect.Sequence([oldestMarked, otherCard, newerUnmarked], all.Value.Select(static p => p.Id));

        var cardOnly = await store.List(_board, _cardA, ct);
        Expect.True(cardOnly.IsSuccess);
        Expect.Sequence([oldestMarked, newerUnmarked], cardOnly.Value.Select(static p => p.Id));
    }

    [Fact]
    public async Task Removed_page_says_so_where_it_was_shown()
    {
        var store = Create();
        var id = CanvasId.New(new SequentialIdGenerator());
        var ct = TestContext.Current.CancellationToken;

        _ = await store.Save(Page(id, _cardA, "Status", new string('c', 64), KnownInstants.Epoch), ct);

        var removed = await store.Remove(id, ct);
        Expect.True(removed.IsSuccess);
        Expect.True(removed.Value.Removed);

        var read = await store.Get(id, ct);
        Expect.True(read.IsSuccess);
        Expect.True(read.Value is { Removed: true, Blocks.Count: 0 });

        var listed = await store.List(_board, card: null, ct);
        Expect.True(listed.IsSuccess);
        Expect.Equal(0, listed.Value.Count);

        var markRemoved = await store.Mark(id, marked: true, ct);
        Expect.True(markRemoved.IsError);
        Expect.Equal(SindriErrors.CanvasNotFound.Code, markRemoved.Error.Code);

        var saveRemoved = await store.Save(Page(id, _cardA, "Revived", new string('f', 64), KnownInstants.Epoch.AddMinutes(1)), ct);
        Expect.True(saveRemoved.IsError);
        Expect.Equal(SindriErrors.CanvasNotFound.Code, saveRemoved.Error.Code);
    }

    [Fact]
    public async Task Saving_an_existing_id_on_another_board_or_card_is_refused()
    {
        var store = Create();
        var id = CanvasId.New(new SequentialIdGenerator());
        var ct = TestContext.Current.CancellationToken;

        _ = await store.Save(Page(id, _cardA, "One", new string('d', 64), KnownInstants.Epoch), ct);
        var moved = await store.Save(Page(id, _cardB, "Moved", new string('e', 64), KnownInstants.Epoch), ct);

        Expect.True(moved.IsError);
        Expect.Equal(SindriErrors.CanvasInvalid.Code, moved.Error.Code);
    }

    [Fact]
    public async Task Invalid_content_hash_is_refused()
    {
        var store = Create();
        var id = CanvasId.New(new SequentialIdGenerator());
        var ct = TestContext.Current.CancellationToken;

        var bad = await store.Save(Page(id, card: null, "Bad hash", "../escape", KnownInstants.Epoch), ct);

        Expect.True(bad.IsError);
        Expect.Equal(SindriErrors.CanvasInvalid.Code, bad.Error.Code);
    }

    private static CanvasPage Page(CanvasId id, BoardCardId? card, string title, string hash, DateTimeOffset at) =>
        new(id, _board, title, Version: 1, hash)
        {
            Card = card,
            UpdatedAt = at,
            Blocks = [new CanvasBlock("text") { Text = title }],
        };
}
