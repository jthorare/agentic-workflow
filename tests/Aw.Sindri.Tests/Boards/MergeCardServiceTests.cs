using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Only the owner merges from a card (issue 6029). The forge is a fake: no test touches a real pull request.</summary>
[Trait("Lane", "integration")]
public sealed partial class MergeCardServiceTests
{
    private const string Head = "0123456789abcdef0123456789abcdef01234567";
    private const string Pushed = "fedcba9876543210fedcba9876543210fedcba98";

    private static readonly PullRepo _repo = new("github.com", "acme", "api");

    private readonly FakePullRequests _forge = new(["github.com"]);
    private CardGateRig _rig = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_owners_press_merges_the_head_that_was_seen()
    {
        var card = await Card(Green(1));

        var merged = await Press(card);

        Assert.True(merged.IsSuccess, merged.IsError ? merged.Error.Message : null);
        Assert.Equal(Head, Assert.Single(_forge.Merges).ExpectedHead);
        Assert.Equal(("acme/api#1", Head, MergeAllowance.Press), (merged.Value.Pull, merged.Value.Head, merged.Value.AllowedBy.How));
    }

    [Fact]
    public async Task A_paired_devices_press_merges_the_head_that_was_seen_and_records_the_remote_actor()
    {
        var card = await Card(Green(1));
        var device = DeviceId.From("dev_" + new string('2', 32));
        using var entered = _rig.H.Boards.Slice.Callers.Enter(CallerContext.Remote(device, _rig.H.Boards.Slice.Ids));
        var service = new MergeCardService(_rig.H.Boards.Slice.Callers, _rig.H.Cards(), _rig.Gate, _forge, new InMemoryProfiles(), _rig.H.Boards.Slice.Clock, Look());

        var merged = await service.Handle(Shown(card), Token);

        Assert.True(merged.IsSuccess, merged.IsError ? merged.Error.Message : null);
        Assert.Equal(Head, Assert.Single(_forge.Merges).ExpectedHead);
        Assert.Equal("remote:" + device.Value, merged.Value.AllowedBy.Actor);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_agent_session_or_the_home_Mate_asks_for_a_merge_and_nothing_merges(bool mate)
    {
        var card = await Card(Green(1));

        var caller = A.Caller();
        var refused = await Press(card, caller: mate ? caller.Mate() : caller.Session());

        Assert.Empty(_forge.Calls);
        Assert.Equal("SND-MERGE-001", refused.Error.Code);
    }

    [Fact]
    public async Task A_head_that_moved_merges_nothing()
    {
        var pull = Green(1);
        var card = await Card(pull);
        pull.HeadSha = Pushed;
        pull.ChecksSha = Pushed;

        var refused = await Press(card);

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-MERGE-002", refused.Error.Code);
    }

    [Theory]
    [InlineData(PullChecksState.Failing)]
    [InlineData(PullChecksState.Pending)]
    [InlineData(PullChecksState.None)]
    public async Task A_check_that_is_not_green_merges_nothing(PullChecksState checks)
    {
        var pull = Green(1);
        pull.ChecksState = checks;

        var refused = await Press(await Card(pull));

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-MERGE-005", refused.Error.Code);
    }

    [Theory]
    [InlineData("build", "The check 'build' did not finish as a pass; nothing was merged")]
    [InlineData(null, "A check failed; nothing was merged")]
    public async Task A_failed_check_is_named_when_the_forge_names_it(string? name, string said)
    {
        var pull = Green(1);
        pull.ChecksState = PullChecksState.Failing;
        if (name is not null)
        {
            pull.FailingChecks.Add(name);
        }

        var refused = await Press(await Card(pull));

        Assert.Empty(_forge.Merges);
        Assert.Contains(said, refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_draft_merges_nothing()
    {
        var pull = Green(1);
        pull.Draft = true;

        var refused = await Press(await Card(pull));

        Assert.Empty(_forge.Merges);
        Assert.Contains("draft", refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_press_merges_once()
    {
        var card = await Card(Green(1));

        var both = await Task.WhenAll(Task.Run(async () => await Press(card), Token), Task.Run(async () => await Press(card), Token));

        Assert.All(both, static one => Assert.True(one.IsSuccess));
        _ = Assert.Single(_forge.Merges);
    }

    [Fact]
    public async Task A_card_without_an_open_pull_request_merges_nothing()
    {
        var card = await Card();

        var refused = await Press(card);

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-MERGE-005", refused.Error.Code);
    }

    [Fact]
    public async Task A_card_with_two_open_pull_requests_merges_nothing()
    {
        var card = await Card(Green(1));
        _ = Green(2);
        var linked = await _rig.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Pr, "acme/api#2"), Token);
        Assert.True(linked.IsSuccess, linked.IsError ? linked.Error.Message : null);
        await _rig.H.Boards.CatchUp();

        var refused = await Press(card);

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-MERGE-005", refused.Error.Code);
    }

    [Fact]
    public async Task A_forge_that_cannot_be_read_merges_nothing_and_says_why()
    {
        var card = await Card(Green(1));
        _forge.GetFailure = new Error("SND-FORGE-004", ErrorKind.Unavailable, "GitHub can't be reached");

        var refused = await Press(card);

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-FORGE-004", refused.Error.Code);
    }

    [Fact]
    public async Task The_question_before_a_merge_names_the_head_and_the_blocker_and_merges_nothing()
    {
        var pull = Green(1);
        pull.Draft = true;
        var card = await Card(pull);

        var looked = await new GetCardMergeService(_rig.H.Cards(), Look(), new InMemoryProfiles()).Handle(new GetCardMergeRequest(card.Value), Token);

        Assert.Equal(("acme/api#1", Head), (looked.Value.Pull, looked.Value.Head));
        Assert.Contains("draft", looked.Value.Blocker, StringComparison.Ordinal);
        Assert.Empty(_forge.Merges);
    }

    private FakePull Green(int number)
    {
        var pull = _forge.Add(_repo, number, string.Create(CultureInfo.InvariantCulture, $"work/{number}"), Head);
        pull.ChecksState = PullChecksState.Passing;
        Reviewed(number, pull, "APPROVED", Head);
        return pull;
    }

    private async Task<BoardCardId> Card(FakePull? pull = null, string? boardRepo = "acme/api")
    {
        _rig = await CardGateRig.Start();
        var board = BoardId.From("brd-api");
        await _rig.H.Record(EventTypes.BoardCreated, new BoardCreated(board, "Api", DefaultBoard.Columns, boardRepo), "board.created:brd-api");
        await _rig.H.Boards.CatchUp();
        var upsert = new BoardCardUpsert(board, BoardCardIds.Local("a"), "Card a", PrimaryPr: pull is null ? null : "acme/api#1");
        var card = (await _rig.H.Cards().Upsert(upsert, Token)).Value.Card.Id;
        await _rig.H.Boards.CatchUp(); // why: the service reads the card from the views
        return card;
    }

    private async Task<Result<MergeCardResponse>> Press(BoardCardId card, CallerContextBuilder? caller = null)
    {
        using var entered = _rig.H.Boards.Slice.Callers.Enter((caller ?? A.Caller().Human()).Build());
        var service = new MergeCardService(_rig.H.Boards.Slice.Callers, _rig.H.Cards(), _rig.Gate, _forge, new InMemoryProfiles(), _rig.H.Boards.Slice.Clock, Look());
        return await service.Handle(Shown(card), Token);
    }
}
