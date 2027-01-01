using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.PhonePush;

namespace Aw.Sindri.Tests.Mate;

/// <summary>An in-memory world for a card's agent asking the home Mate (issue 6109).</summary>
internal sealed class AskMateWorld
{
    public const string CardId = "crd_0123456789abcdef";
    public const string OtherCardId = "crd_fedcba9876543210";
    public const string Launch = "LCH-00000000000000000000000000000001";

    public FakePhoneSends Phones { get; } = new();

    public MateChatWorld Chat { get; } = new();

    public FakeCards Cards { get; } = new();

    public FakeLiveAgent Live { get; } = new();

    public ScrubbingText Scrubber { get; } = new();

    public MateAskGate Gate { get; }

    public AskMateWorld()
    {
        Gate = new MateAskGate(Chat.Clock);
        Cards.Add(BoardCardId.From(CardId), archived: false);
        Cards.Add(BoardCardId.From(OtherCardId), archived: false);
        Live.Owned.Add((BoardCardId.From(CardId), LaunchId.From(Launch)));
    }

    public static CallerContext CardAgent(string launch = Launch) => A.Caller().Launched(launch).Build();

    public IService<AskMateRequest, MateAskView> Ask(CallerContext? caller = null) =>
        new AskMateService(Chat.Seats(), Chat.Terminal, Gate, Rights(caller), Phones);

    public IService<GetMateAskRequest, MateAskView> Read(CallerContext? caller = null) =>
        new GetMateAskService(Gate, Rights(caller));

    public IService<AnswerMateAskRequest, MateAskView> Answer(CallerContext? caller = null) =>
        new AnswerMateAskService(Gate, Rights(caller), Phones);

    private MateAskRights Rights(CallerContext? caller) =>
        new(new FixedCallerContextAccessor(caller ?? CardAgent()), Cards, Live, Scrubber);

    internal sealed class FakeCards : IBoardCards
    {
        private readonly Dictionary<BoardCardId, BoardCardDetail> _cards = [];

        public void Add(BoardCardId id, bool archived) =>
            _cards[id] = new BoardCardDetail(
                new BoardCardRow(id, BoardId.From("brd_0123456789abcdef"), "In Progress", "Work item", "ENG-1", PrimaryPr: null, HandsOff: false, Version: 1, KnownInstants.Epoch) { Archived = archived },
                [],
                []);

        public ValueTask<Result<BoardCardDetail?>> Get(BoardCardId card, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(_cards.GetValueOrDefault(card)));

        public ValueTask<Result<BoardCardWritten>> Upsert(BoardCardUpsert upsert, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Link(BoardCardLinking link, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Reopen(BoardCardReopening reopen, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<BoardCardWritten>>> ReopenReverted(string revertedPr, string revertPr, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> SetHandsOff(BoardCardFlagging flag, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> Move(BoardCardMoving move, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<BoardCardWritten>> SetRemoved(BoardCardArchiving archiving, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    internal sealed class FakeLiveAgent : ICardLiveAgent
    {
        public HashSet<(BoardCardId Card, LaunchId Launch)> Owned { get; } = [];

        public ValueTask<Result<bool>> Has(BoardCardDetail card, LaunchId launch, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(Owned.Contains((card.Card.Id, launch))));

        public ValueTask<Result<CardAgentTold>> Tell(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<CardAgentTold>> Told(CardWake wake, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<long>> Number(BoardCardDetail card, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<bool>> Never(BoardCardDetail card, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<bool>> Unstarted(CardWake wake, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<bool>> Carried(CardWake wake, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    internal sealed class ScrubbingText : ITextScrubber
    {
        public string Scrub(string text) => text.Replace("ghp_secretvalue", "[REDACTED]", StringComparison.Ordinal);
    }
}
