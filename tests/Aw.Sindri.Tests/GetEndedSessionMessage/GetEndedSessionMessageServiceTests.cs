using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.GetEndedSessionMessage;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ListSessions;
using Aw.Sindri.Tests.Sessions;

namespace Aw.Sindri.Tests.GetEndedSessionMessage;

/// <summary>Issue 7009: the owner reads what a recently ended session said last; no agent does.</summary>
[Lane(TestLane.Unit)]
public sealed class GetEndedSessionMessageServiceTests
{
    private readonly SessionsRig _r = new();
    private readonly Conversations _said = new();

    private GetEndedSessionMessageService Service() => new(_r.Snapshot, _said, _r.Base.Callers);

    private async Task<Result<GetEndedSessionMessageResponse>> Ask(SessionRef? session = null) =>
        await Service().Handle(new GetEndedSessionMessageRequest(session ?? SessionsRig.Claude().Ref), SessionsRig.Token);

    private void End(ObservedSession session) => _ = _r.Publish([SessionsRig.Codex()], [new EndedSession(session, SessionData.T0.AddMinutes(4))]);

    [Fact]
    public async Task The_owner_reads_the_last_message_of_an_ended_session()
    {
        End(SessionsRig.Claude());
        _said.Text = "All done. Shall I open the pull request?";
        using var human = _r.Human();

        var answer = await Ask();

        Assert.Equal(new GetEndedSessionMessageResponse("said", "All done. Shall I open the pull request?"), answer.Value);
        Assert.Equal(["claude-code/" + SessionsRig.ClaudeId], _said.Asked);
    }

    [Fact]
    public async Task A_message_that_lost_its_start_says_so()
    {
        End(SessionsRig.Claude());
        _said.Text = "..." + new string('x', IAgentLastMessage.MaxCharacters);
        using var human = _r.Human();

        Assert.True((await Ask()).Value.Cut);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_conversation_without_a_message_or_without_a_file_is_missing(bool hasFile)
    {
        End(SessionsRig.Claude());
        _said.HasFile = hasFile;
        using var human = _r.Human();

        Assert.Equal(new GetEndedSessionMessageResponse("missing"), (await Ask()).Value);
    }

    [Fact]
    public async Task A_session_whose_id_the_agent_never_reported_is_unrecorded_and_nothing_is_read()
    {
        End(SessionsRig.Cursor());
        using var human = _r.Human();

        Assert.Equal(new GetEndedSessionMessageResponse("unrecorded"), (await Ask(SessionsRig.Cursor().Ref)).Value);
        Assert.Empty(_said.Asked);
    }

    [Fact]
    public async Task A_live_or_unknown_session_is_not_found_and_nothing_is_read()
    {
        End(SessionsRig.Claude());
        using var human = _r.Human();

        var live = await Ask(SessionsRig.Codex().Ref);
        var unknown = await Ask(new SessionRef(AgentId.From("codex"), SessionId.From("not-here")));

        Assert.Equal(["SND-SESSION-404", "SND-SESSION-404"], [live.Error.Code, unknown.Error.Code]);
        Assert.Empty(_said.Asked);
    }

    [Fact]
    public async Task Before_the_first_pass_no_session_is_found()
    {
        using var human = _r.Human();

        Assert.Equal("SND-SESSION-404", (await Ask()).Error.Code);
    }

    [Fact]
    public async Task No_agent_reads_it_not_even_in_its_own_repo_no_service_and_no_paired_device()
    {
        End(SessionsRig.Claude());
        _said.Text = "private";

        List<string> codes = [];
        foreach (var enter in (Func<IDisposable>[])[() => _r.SessionOf("api"), _r.SessionWithoutRepo, () => _r.Base.Callers.Enter(A.Caller().Mate().Build()), () => _r.Base.Callers.Enter(A.Caller().Service("workflow").Build()), _r.PairedDevice])
        {
            using var caller = enter();
            codes.Add((await Ask()).Error.Code);
        }

        codes.Add((await Ask()).Error.Code);   // no caller at all
        Assert.All(codes, static code => Assert.Equal("SND-AUTH-002", code));
        Assert.Empty(_said.Asked);
    }

    private sealed class Conversations : IAgentConversations
    {
        internal string? Text { get; set; }

        internal bool HasFile { get; set; } = true;

        internal List<string> Asked { get; } = [];

        public ValueTask<AgentConversation?> Read(string agentSession, AgentId? agent, CancellationToken cancellationToken)
        {
            Asked.Add($"{agent?.Value}/{agentSession}");
            return ValueTask.FromResult(HasFile ? new AgentConversation(Text, "/work/api", SessionData.T0) : null);
        }
    }
}
