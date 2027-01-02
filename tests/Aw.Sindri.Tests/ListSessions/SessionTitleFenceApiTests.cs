using Aw.Sindri.Contracts.Routes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ListSessions;

/// <summary>GET /sindri/sessions and one session through the real host: a session caller is served titles like on the board.</summary>
public sealed class SessionTitleFenceApiTests
{
    private const string SessionTitle = "Rate limit the export";

    // as it sits inside a JSON string
    private const string Fenced = "<untrusted source=\\\"sindri:session\\\">" + SessionTitle + "</untrusted>";

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task Session_titles_are_served_to_a_session_like_on_the_board_and_plain_to_the_owner()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct,
            extra: static services => _ = services.Replace(ServiceDescriptor.Singleton<ISessionSnapshot>(new OneTitled())));

        foreach (var url in (string[])["/sindri/sessions", "/sindri/sessions/claude-code/s-1"])
        {
            var session = await host.Http.Ask(Get(url, [(SindriHeaders.Caller, "session"), (SindriHeaders.Repo, "any")]));
            var owner = await host.Http.Ask(Get(url, Human(host.Token.Value)));

            Assert.True(session.Status == System.Net.HttpStatusCode.OK && session.Body.Contains(Fenced, StringComparison.Ordinal), $"{url} for a session: {session.Status} {session.Body}");
            Assert.True(owner.Body.Contains(SessionTitle, StringComparison.Ordinal) && !owner.Body.Contains("<untrusted", StringComparison.Ordinal), $"{url} for the owner: {owner.Status} {owner.Body}");
        }
    }

    private sealed class OneTitled : ISessionSnapshot
    {
        public SessionSnapshot? Current { get; } = new(
            [new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From("s-1")), 1, 1, SessionState.Idle, StateSource.Record, KnownInstants.Epoch) { Title = SessionTitle }],
            [], [], KnownInstants.Epoch);

        public void Publish(SessionSnapshot snapshot)
        {
        }
    }
}
