using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.StartSession;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.StartSession;

/// <summary>The home Mate and an agent session may start an agent: the ledger names the one that did, and the new session gets none of Sindri's secrets.</summary>
public sealed class StartSessionAgentCallerTests : IDisposable
{
    private const string Secret = "not-for-the-agent";

    private readonly StartRig _r = new();

    public void Dispose() => _r.Dispose();

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_agent_starts_another_one_that_is_an_ordinary_session(bool mate)
    {
        _r.Environment.Values["AW_SINDRI_TOKEN"] = Secret;
        _r.Environment.Values["GH_TOKEN"] = Secret;
        var context = mate ? A.Caller().Mate().Build() : A.Caller().Session().Build();
        using var caller = _r.Base.Callers.Enter(context);

        var started = await _r.Service().Handle(
            new StartSessionRequest(RepoName.From("demo"), AgentId.From("claude-code"), "fix the flaky test", Worktree: false, ActId.From("k3j9x0a1")),
            TestContext.Current.CancellationToken);

        Assert.True(started.IsSuccess, started.IsError ? started.Error.ToString() : null);
        var session = Assert.Single(_r.Host.Started);
        Assert.Equal("1", session.Env["AW_SINDRI_ONEOFF"]);
        Assert.DoesNotContain(Secret, session.Env.Values, StringComparer.Ordinal);
        var recorded = Assert.Single(_r.Base.Store.Events, static e => string.Equals(e.Envelope.Type, EventTypes.AgentOp, StringComparison.Ordinal));
        Assert.Equal(context.Actor, recorded.Envelope.Actor);
    }
}
