using System.Net;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Messages;

/// <summary>
/// 'sindri messages connect [--manifest]' (messages spec §5.1, §8.4, §10): a session is refused before the prompt, a wrong prefix is refused with no POST,
/// --manifest needs no control plane, and the exit code is 1 for the codes the owner can fix or retry, 2 for the rest.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class MessagesConnectVerbTests : IDisposable
{
    private const string Connected = "{\"connection\":\"slack:messages\",\"workspace\":\"T0HARBOR\",\"user\":\"U0JOI\",\"manifest\":null}";

    private static readonly FakeControlPlaneProbe _up = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly string _token = string.Concat("xo", "xp-", "1234567890-", "A0B1C2D3E4");   // why: split so no token-shaped literal sits in the source

    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private int _starts;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    [Fact]
    public async Task A_session_is_refused_with_SND_AUTH_002_before_any_prompt()
    {
        var api = new Api(HttpStatusCode.OK, Connected);
        var prompts = new Prompts(_token);

        var code = await Verb(api, prompts, new AgentSession(Terminal: true, Prover: false, Launch: "launch-1")).Run(["connect"], TestContext.Current.CancellationToken);

        Assert.Equal((2, 0, 0), (code, prompts.Asked, api.Calls));
        Assert.Contains("SND-AUTH-002", _error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("xo", "xb-")]
    [InlineData("xa", "pp-1-")]
    [InlineData("xo", "xc-")]
    public async Task A_wrong_prefix_is_refused_here_with_no_post(string head, string tail)
    {
        var api = new Api(HttpStatusCode.OK, Connected);
        var prompts = new Prompts(head + tail + "0000000000-A0B1C2D3E4");

        var code = await Verb(api, prompts).Run(["connect"], TestContext.Current.CancellationToken);

        Assert.Equal((2, 1, 0), (code, prompts.Asked, api.Calls));
        Assert.Contains("SND-MSG-030", _error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("A0B1C2D3E4", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_terminal_is_refused_without_a_prompt()
    {
        var api = new Api(HttpStatusCode.OK, Connected);
        var prompts = new Prompts(_token, interactive: false);

        var code = await Verb(api, prompts).Run(["connect"], TestContext.Current.CancellationToken);

        Assert.Equal((2, 0, 0), (code, prompts.Asked, api.Calls));
    }

    [Fact]
    public async Task Connect_posts_the_typed_token_and_names_the_workspace()
    {
        var api = new Api(HttpStatusCode.OK, Connected);

        var code = await Verb(api, new Prompts(" " + _token + "\n")).Run(["connect"], TestContext.Current.CancellationToken);

        Assert.Equal((0, 1), (code, api.Calls));
        Assert.Equal("POST /sindri/messages/connect", api.Request);
        Assert.Contains("\"token\":\"" + _token + "\"", api.Body, StringComparison.Ordinal);
        Assert.Contains("T0HARBOR", _out.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(_token, _out.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Manifest_prints_the_yaml_and_the_link_without_a_control_plane()
    {
        var api = new Api(HttpStatusCode.OK, Connected);
        var prompts = new Prompts(_token);

        var code = await Verb(api, prompts, probe: new FakeControlPlaneProbe()).Run(["connect", "--manifest"], TestContext.Current.CancellationToken);

        Assert.Equal((0, 0, 0, 0), (code, api.Calls, prompts.Asked, _starts));
        Assert.Contains(MessagesManifest.Yaml, _out.ToString(), StringComparison.Ordinal);
        Assert.Contains(MessagesManifest.CreateAppLink.AbsoluteUri, _out.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("connect", "--bogus")]
    [InlineData("disconnect")]
    public async Task An_unknown_form_is_refused_and_calls_nothing(params string[] args)
    {
        var api = new Api(HttpStatusCode.OK, Connected);

        var code = await Verb(api, new Prompts(_token)).Run(args, TestContext.Current.CancellationToken);

        Assert.Equal((2, 0, 0), (code, api.Calls, _starts));
    }

    [Theory]
    [InlineData("SND-MSG-001", 1)]
    [InlineData("SND-MSG-002", 1)]
    [InlineData("SND-MSG-003", 1)]
    [InlineData("SND-MSG-005", 1)]
    [InlineData("SND-MSG-019", 1)]
    [InlineData("SND-MSG-024", 1)]
    [InlineData("SND-MSG-033", 1)]
    [InlineData("SND-MSG-030", 2)]
    [InlineData("SND-MSG-029", 2)]
    [InlineData("SND-CONN-012", 2)]
    public void The_exit_code_is_1_for_the_retry_codes_and_2_for_the_rest(string code, int exit) =>
        Assert.Equal(exit, MessagesConnectVerbs.Exit(new Error(code, ErrorKind.Invalid, "x"), printed: 2));

    [Fact]
    public void Not_running_keeps_the_exit_Output_chose() =>
        Assert.Equal(1, MessagesConnectVerbs.Exit(SindriErrors.NotRunning.With("down"), printed: 1));

    private MessagesConnectVerbs Verb(Api api, Prompts prompts, AgentSession? session = null, FakeControlPlaneProbe? probe = null)
    {
        var caller = CallerHeaders.For(session ?? new AgentSession(Terminal: true, Prover: false), InMemoryHumanTokenStore.WithToken(), _ => ValueTask.FromResult((RepoName?)null));
        var client = new ControlPlaneClient(probe ?? _up, SliceHarness.Json, caller, handler: api);
        return new MessagesConnectVerbs(client, new Output(_out, _error, SliceHarness.Json), (_, _) => Started(), prompts, caller);
    }

    private Task<Error?> Started()
    {
        _starts++;
        return Task.FromResult<Error?>(result: null);
    }

    private sealed class Prompts(string answer, bool interactive = true) : ISecretPrompts
    {
        public int Asked { get; private set; }

        public bool Interactive => interactive;

        public ValueTask<string?> AskSecret(string question, CancellationToken cancellationToken)
        {
            Asked++;
            return ValueTask.FromResult<string?>(answer);
        }
    }

    private sealed class Api(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        public string? Request { get; private set; }

        public string Body { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Request = $"{request.Method} {request.RequestUri?.AbsolutePath}";
            Body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
