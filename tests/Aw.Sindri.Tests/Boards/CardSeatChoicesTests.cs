using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.StartSession;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The agents a seat offers for a card's next Start (issues 6916 and 7468).</summary>
[Lane(TestLane.Unit)]
public sealed class CardSeatChoicesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BoardCardDetail Card(string? agent = null) => BoardCardDetail.Of(
        new BoardCardRow(BoardCardId.From("crd-1"), BoardId.From("brd-1"), "To Do", "Plan the route", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 1, KnownInstants.Epoch) { Agent = agent }, []);

    private static readonly ProfileHash _hash = ProfileHash.From(new string('a', 64));

    private static FixedProfile Profile(string? target = null) => new(Results.Success<LoadedProfile?>(
        target is null ? null : new LoadedProfile(new SindriProfile(1, "thor", Workflow: new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: AgentId.From(target)))), _hash, "/profile.yaml")));

    private static async Task<CardAgentSeat> Read(CardAgentSeat seat, bool installed = true, string? agent = null, IApprovedProfile? profiles = null)
    {
        var checks = new FakeStartChecks { Installed = installed };
        var catalog = new AgentCatalog([AgentEntries.ClaudeCode, AgentEntries.Codex, AgentEntries.Antigravity]);
        return (await new CardSeatChoices(new Fixed(seat), catalog, checks, profiles ?? Profile()).Read(Card(agent), Token)).Value;
    }

    private static CardAgentSeat Seat(string state, bool resumable = false, string route = "wake") => new(0, "none", state, route, resumable, 0, []);

    [Theory]
    [InlineData("none")]
    [InlineData("ended")]
    public async Task A_seat_whose_next_start_is_a_new_conversation_offers_three_agents(string state)
    {
        var seat = await Read(Seat(state));

        Assert.Equal(["Antigravity", "Claude Code", "Codex"], seat.Choices!.Select(static c => c.Name), StringComparer.Ordinal);
        Assert.Equal("claude-code", Assert.Single(seat.Choices!, static c => c.Picked).Id.Value);
        Assert.All(seat.Choices!, static c => Assert.Null(c.Missing));
    }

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

        Assert.Equal(["Antigravity", "Claude Code", "Codex", "Cursor"], seat.Choices!.Select(static c => c.Name), StringComparer.Ordinal);
        Assert.Equal("cursor", Assert.Single(seat.Choices!, static c => c.Picked).Id.Value);
    }

    [Theory]
    [InlineData("codex")]
    [InlineData("antigravity")]
    [InlineData("cursor")]
    public async Task A_card_without_an_override_marks_the_profiles_workflow_agent_target(string target)
    {
        var seat = await Read(Seat("none"), profiles: Profile(target));

        Assert.Equal(target, Assert.Single(seat.Choices!, static c => c.Picked).Id.Value);
    }

    [Fact]
    public async Task A_cards_explicit_agent_wins_over_the_profiles_workflow_agent_target()
    {
        var seat = await Read(Seat("none"), agent: "antigravity", profiles: Profile("codex"));

        Assert.Equal("antigravity", Assert.Single(seat.Choices!, static c => c.Picked).Id.Value);
    }

    [Fact]
    public async Task An_invalid_profile_falls_back_to_claude_code()
    {
        var seat = await Read(Seat("none"), profiles: new FixedProfile(SindriErrors.ProfileInvalid.With("bad yaml")));

        Assert.Equal("claude-code", Assert.Single(seat.Choices!, static c => c.Picked).Id.Value);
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

    private sealed class FixedProfile(Result<LoadedProfile?> result) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult(result);
    }
}
