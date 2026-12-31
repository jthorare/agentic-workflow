using System.Net;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Api;

/// <summary>What the client sends to switch the Centralized Mate and reads back from GET /sindri/mate (issue 5696).</summary>
[Lane(TestLane.Unit)]
public sealed class SindriApiClientMateSwitchTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    [Fact]
    public async Task SwitchMate_posts_the_provider_and_reads_the_updated_agent_and_model()
    {
        const string reply = """{"state":"running","session":"snd-mate","forwarderPort":4242,"socket":"sindri-launch","attach":"tmux attach","note":"Codex answers now.","provider":"codex","model":"astra"}""";
        using var handler = new Canned(reply);
        using var http = new HttpClient(handler);

        var switched = await new SindriApiClient(http, new InMemoryHumanToken("tok-1"), TimeProvider.System)
            .SwitchMate(_url, new SwitchMateBody("codex", "astra"), TestContext.Current.CancellationToken);

        Assert.True(switched.IsSuccess, switched.IsError ? switched.Error.Message : string.Empty);
        Assert.Equal(("/sindri/mate/switch", """{"provider":"codex","model":"astra"}"""), handler.Seen);
        Assert.Equal(("running", "codex", "astra", "Codex answers now."), (switched.Value.State, switched.Value.Provider, switched.Value.Model, switched.Value.Note));

        var providerOnly = await new SindriApiClient(http, new InMemoryHumanToken("tok-1"), TimeProvider.System)
            .SwitchMate(_url, new SwitchMateBody("codex"), TestContext.Current.CancellationToken);
        Assert.True(providerOnly.IsSuccess);
        Assert.Equal(("/sindri/mate/switch", """{"provider":"codex"}"""), handler.Seen);
    }

    [Fact]
    public async Task GetMate_reads_the_running_mates_provider_and_model()
    {
        const string reply = """{"state":"running","session":"snd-mate","forwarderPort":4242,"provider":"claude-code","model":"opus"}""";
        using var handler = new Canned(reply);
        using var http = new HttpClient(handler);

        var read = await new SindriApiClient(http, new InMemoryHumanToken("tok-1"), TimeProvider.System)
            .GetMate(_url, TestContext.Current.CancellationToken);

        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : string.Empty);
        Assert.Equal(("running", "claude-code", "opus"), (read.Value.State, read.Value.Provider, read.Value.Model));
    }

    private sealed class Canned(string reply) : HttpMessageHandler
    {
        internal (string Path, string Body) Seen { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Seen = (request.RequestUri!.AbsolutePath, body);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(reply, Encoding.UTF8, "application/json") };
        }
    }
}
