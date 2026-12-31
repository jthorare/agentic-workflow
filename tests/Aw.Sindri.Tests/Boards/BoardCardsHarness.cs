using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The card writer over an in-memory ledger and views (issue 5247), with two boards recorded and folded. The writer's "wait for the views" folds the ledger into the views, as
/// the projector does a moment after an append; <see cref="Lagging"/> gives a writer whose first waits find the views behind.
/// </summary>
internal sealed class BoardCardsHarness
{
    internal static readonly BoardId Work = BoardId.From("brd-work");
    internal static readonly BoardId Bugs = BoardId.From("brd-bugs");
    internal const string Issue = "6f1c2a34-0b5d-4c8e-9a71-2d3e4f5a6b7c";
    internal const string OtherIssue = "0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d";

    private static readonly string[] _cardViews = [ViewNames.Boards, ViewNames.BoardCards, ViewNames.BoardCardHistory];

    private BoardCardsHarness(BoardsHarness boards)
    {
        Boards = boards;
    }

    internal BoardsHarness Boards { get; }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static async Task<BoardCardsHarness> Start(bool lease = true)
    {
        var h = new BoardCardsHarness(await BoardsHarness.Start(lease: true));
        await h.Record(EventTypes.BoardCreated, new BoardCreated(Work, "Work", DefaultBoard.Columns, Repo: null), "board.created:" + Work.Value);
        await h.Record(EventTypes.BoardCreated, new BoardCreated(Bugs, "Bugs", DefaultBoard.Columns, Repo: null), "board.created:" + Bugs.Value);
        await h.Boards.CatchUp();
        if (!lease)
        {
            h.Boards.Slice.Held.Clear();
        }

        return h;
    }

    /// <summary>The writer; its wait folds the ledger into the views.</summary>
    internal BoardCards Cards(ICardAutomationGate? gate = null) => Cards(new PassThroughScrubber(), gate);

    /// <summary>The writer with a custom scrubber; its wait folds the ledger into the views.</summary>
    internal BoardCards Cards(ITextScrubber scrubber, ICardAutomationGate? gate = null) => new(Boards.Views.Views, Boards.Slice.Store, Boards.Slice.Held, Boards.Slice.Events, new Folding(this, lag: 0), scrubber, gate ?? Gate());

    /// <summary>A writer whose first <paramref name="waits"/> waits leave the views where they were: what a second writer sees while the first one's event is not folded yet.</summary>
    internal BoardCards Lagging(int waits, ICardAutomationGate? gate = null) => new(Boards.Views.Views, Boards.Slice.Store, Boards.Slice.Held, Boards.Slice.Events, new Folding(this, waits), new PassThroughScrubber(), gate ?? Gate());

    /// <summary>The per-card lock of one process, over the same views and ledger; its check folds the ledger into the views like the writer's wait.</summary>
    internal CardAutomationGate Gate() => new(Boards.Views.Views, Boards.Slice.Store, new Folding(this, lag: 0));

    /// <summary>A projector status whose Wait folds the ledger into the views.</summary>
    internal IProjectorStatus Progress() => new Folding(this, lag: 0);

    /// <summary>Appends an event another writer recorded (a move, a hands-off flag), without folding it.</summary>
    internal async Task Record<TPayload>(string type, TPayload payload, string key)
    {
        // why: the harness holds the lease from Start until a test releases it
        var grant = Boards.Slice.Held.Current!;
        _ = (await Boards.Slice.Store.Append(Boards.Slice.Events.Entry(type, payload, key), grant, Token)).Value;
    }

    /// <summary>A restart with a projector rebuild: the card views are emptied and folded again from the ledger.</summary>
    internal async Task Rebuild()
    {
        _ = (await Boards.Views.Views.Reset(_cardViews, ViewSchema.Version, Boards.Slice.Clock.GetUtcNow(), 0, Token)).Value;
        await Boards.CatchUp();
        _ = (await Boards.Views.Views.FinishRebuild(Token)).Value;
    }

    internal async Task<IReadOnlyList<BoardCardRow>> AllCards()
    {
        await Boards.CatchUp();
        return (await Boards.Views.Views.List<BoardCardRow>(ViewNames.BoardCards, Token)).Value;
    }

    internal async Task<BoardCardDetail> Detail(BoardCardId card)
    {
        await Boards.CatchUp();
        // why: the tests read cards they wrote
        return (await Cards().Get(card, Token)).Value!;
    }

    internal int Count(string type) => Boards.Slice.Store.Events.Count(e => string.Equals(e.Envelope.Type, type, StringComparison.Ordinal));

    internal static string Json<T>(T value) => System.Text.Encoding.UTF8.GetString(AwJson.Serialize(value, SliceHarness.Json));

    internal sealed class Folding(BoardCardsHarness harness, int lag) : IProjectorStatus
    {
        private int _left = lag;

        public ViewsStatus Current => harness.Boards.Views.Progress.Current;

        public async ValueTask<Result<Unit>> WaitFor(long sequence, TimeSpan limit, CancellationToken cancellationToken)
        {
            if (_left > 0)
            {
                _left--;
                return Unit.Value;
            }

            await harness.Boards.CatchUp();
            return Unit.Value;
        }
    }
}
