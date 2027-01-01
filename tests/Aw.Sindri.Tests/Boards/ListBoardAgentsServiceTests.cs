using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Launch;
using Aw.Sindri.Tests.StartSession;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The agents listed for a board's new cards (issues 7014 and 7468): marks the live profile's workflow.agent.target, else Claude Code.</summary>
[Lane(TestLane.Unit)]
public sealed class ListBoardAgentsServiceTests
{
    private static readonly BoardId _board = BoardId.From("brd-1");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ListBoardAgentsService Service(IApprovedProfile profiles) => new(
        new BoardViews(new BoardRow(_board, "Work", ["To Do"], Repo: null, KnownInstants.Epoch)),
        new AgentCatalog([AgentEntries.ClaudeCode, AgentEntries.Codex, AgentEntries.Antigravity]),
        new FakeStartChecks(),
        new FixedCallerContextAccessor(A.Caller().Human().Build()),
        UseKey.Picker(profiles));

    [Theory]
    [InlineData(null, "antigravity")]
    [InlineData("codex", "codex")]
    [InlineData("antigravity", "antigravity")]
    [InlineData("cursor", "cursor")]
    public async Task Lists_board_agents_with_the_profiles_workflow_agent_target_marked(string? target, string expected)
    {
        var result = await Service(CardSeatChoicesTests.Profile(target)).Handle(new ListBoardAgentsRequest(_board.Value), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        Assert.Equal(expected, Assert.Single(result.Value.Agents, static a => a.Picked).Id.Value);
    }

    [Fact]
    public async Task An_invalid_profile_falls_back_to_claude_code()
    {
        var result = await Service(new InMemoryProfiles { Live = SindriErrors.ProfileInvalid.With("bad yaml") }).Handle(new ListBoardAgentsRequest(_board.Value), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        Assert.Equal("claude-code", Assert.Single(result.Value.Agents, static a => a.Picked).Id.Value);
    }

    [Fact]
    public async Task An_unexpected_profile_read_error_is_propagated()
    {
        var failure = SindriErrors.ProfileUnreadable.With("disk failed");
        var result = await Service(new InMemoryProfiles { Live = failure }).Handle(new ListBoardAgentsRequest(_board.Value), Token);

        Assert.True(result.IsError);
        Assert.Equal(failure.Code, result.Error.Code);
    }

    private sealed class BoardViews(BoardRow board) : IViewReader
    {
        public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class =>
            ValueTask.FromResult(Results.Success(string.Equals(key, board.Id.Value, StringComparison.Ordinal) ? board as TRow : null));

        public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
