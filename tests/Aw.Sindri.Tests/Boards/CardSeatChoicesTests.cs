using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Launch;
using Aw.Sindri.Tests.StartSession;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The agents a seat offers for a card's next Start (issue 6916).</summary>
[Lane(TestLane.Unit)]
public sealed class CardSeatChoicesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BoardCardDetail Card(string? agent = null) => BoardCardDetail.Of(
        new BoardCardRow(BoardCardId.From("crd-1"), BoardId.From("brd-1"), "To Do", "Plan the route", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 1, KnownInstants.Epoch) { Agent = agent }, []);

    private static async Task<CardAgentSeat> Read(CardAgentSeat seat, bool installed = true, string? agent = null, string? use = null, string? last = null)
    {
        var profiles = new SliceHarness().Profiles;
        if (use is not null)
        {
            profiles.Live = UseKey.Profile(use);
        }

        var checks = new FakeStartChecks { Installed = installed };
        var catalog = new AgentCatalog([AgentEntries.ClaudeCode, AgentEntries.Codex, AgentEntries.Antigravity]);
        return (await new CardSeatChoices(new Fixed(seat with { Provider = last }), catalog, checks, new AgentPicker(catalog, checks, profiles)).Read(Card(agent), Token)).Value;
    }

    private static CardAgentSeat Seat(string state, bool resumable = false, string route = "wake") => new(0, "none", state, route, resumable, 0, []);

    [Theory]
    [InlineData("none")]
    [InlineData("ended")]
    public async Task A_seat_whose_next_start_is_a_new_conversation_offers_three_agents(string state)
    {
        var seat = await Read(Seat(state));

        Assert.Equal(["Claude Code", "Codex", "Antigravity"], seat.Choices!.Select(static c => c.Name), StringComparer.Ordinal);
        Assert.Equal("antigravity", Assert.Single(seat.Choices!, static c => c.Picked).Id.Value);
        Assert.All(seat.Choices!, static c => Assert.Null(c.Missing));
    }

    [Fact]
    public async Task Only_the_agents_this_computer_may_use_are_offered()
    {
        var only = Assert.Single((await Read(Seat("none"), use: "claude-code")).Choices!);

        Assert.Equal(("claude-code", true, null), (only.Id.Value, only.Picked, only.Missing));
    }

    [Fact]
    public async Task The_agent_a_person_put_on_the_card_keeps_its_line_and_says_the_key_leaves_it_out()
    {
        var seat = await Read(Seat("none"), agent: "codex", use: "claude-code");

        Assert.Equal([("claude-code", false, null), ("codex", true, "not in workflow.agent.use")], seat.Choices!.Select(static c => (c.Id.Value, c.Picked, c.Missing)));
    }

    [Fact]
    public async Task A_card_whose_conversation_is_lost_marks_the_agent_it_had() =>
        Assert.Equal("codex", Assert.Single((await Read(Seat("ended"), last: "codex")).Choices!, static c => c.Picked).Id.Value);

    [Fact]
    public async Task An_agent_that_is_not_installed_says_so()
    {
        var seat = await Read(Seat("none"), installed: false);

        Assert.All(seat.Choices!, static c => Assert.Equal("not installed", c.Missing));
    }

    // the closed list shows the marked line, so the card's own agent has one even when it is not one of the three
    [Fact]
    public async Task A_card_with_another_agent_has_a_marked_line_for_it()
    {
        var seat = await Read(Seat("none"), agent: "cursor");

        Assert.Equal(["Claude Code", "Codex", "Antigravity", "Cursor"], seat.Choices!.Select(static c => c.Name), StringComparer.Ordinal);
        Assert.Equal("cursor", Assert.Single(seat.Choices!, static c => c.Picked).Id.Value);
    }

    [Theory]
    [InlineData("working", false, "wake")]
    [InlineData("ended", true, "wake")]
    [InlineData("none", false, "none")]
    public async Task A_seat_that_is_taken_resumes_or_takes_nothing_offers_no_choice(string state, bool resumable, string route) =>
        Assert.Null((await Read(Seat(state, resumable, route))).Choices);

    private sealed class Fixed(CardAgentSeat seat) : ICardSeats
    {
        public ValueTask<Result<CardAgentSeat>> Read(BoardCardDetail card, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(seat));
    }
}
