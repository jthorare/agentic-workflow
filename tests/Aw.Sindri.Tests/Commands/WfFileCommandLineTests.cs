using System.Net;
using System.Text;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Features.ApplyWorkflowOps;
using Aw.Sindri.Features.CreateWorkflow;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'wf create|edit --file x.yaml' through the verb table and the container Program builds for it (#6169): the file is sent as JSON.</summary>
[Collection(ProcessEnvironment.Name)]
public sealed class WfFileCommandLineTests : IDisposable
{
    private const string Yaml = "# a draft\nversion: 1\nname: \"Probe\"\n";

    private static readonly WorkflowSlug _slug = WorkflowSlug.From("yaml-probe");

    private readonly TempHome _home = new();
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private readonly TextWriter _consoleOut = Console.Out;
    private readonly TextWriter _consoleError = Console.Error;

    public WfFileCommandLineTests()
    {
        Console.SetOut(_out);
        Console.SetError(_error);
    }

    public void Dispose()
    {
        Console.SetOut(_consoleOut);
        Console.SetError(_consoleError);
        _out.Dispose();
        _error.Dispose();
        _home.Dispose();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Wf_create_reads_a_yaml_file()
    {
        var api = new Api(Body(new CreateWorkflowResponse(WorkflowId.From("WF-00000000000000000000000000000001"), _slug, 1, "abc")));

        var code = await Run(api, "wf", "create", "yaml-probe", "--file", await Draft());

        Assert.Equal((0, ""), (code, _error.ToString()));
        Assert.Contains("\"name\":\"Probe\"", api.Sent, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Wf_edit_reads_a_yaml_file()
    {
        var api = new Api(Body(new ApplyWorkflowOpsResponse(_slug, 2, "abc")));

        var code = await Run(api, "wf", "edit", "yaml-probe", "--base", "1", "--file", await Draft());

        Assert.Equal((0, ""), (code, _error.ToString()));
        Assert.Contains("\"name\":\"Probe\"", api.Sent, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_a_yaml_reader_the_refusal_says_so_and_never_blames_the_json()
    {
        var client = new ControlPlaneClient(new FakeControlPlaneProbe(), SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: true, Prover: false), InMemoryHumanTokenStore.WithToken(), _ => ValueTask.FromResult((Core.Ids.RepoName?)null)), handler: new Api("{}"));
        var verbs = new WfWriteVerbs(new WorkflowDesk(client, TextReader.Null, _ => Task.FromResult<Kernel.Error?>(null)), new Output(_out, _error, SliceHarness.Json));

        var code = await verbs.Create(["yaml-probe", "--file", await Draft()], TestContext.Current.CancellationToken);

        Assert.Equal(2, code);
        Assert.Contains("no YAML reader", _error.ToString(), StringComparison.Ordinal);
    }

    private static string Body<T>(T value) => Encoding.UTF8.GetString(AwJson.Serialize(value, SliceHarness.Json));

    private async Task<string> Draft()
    {
        var file = Path.Combine(_home.Path, "draft.yaml");
        await File.WriteAllTextAsync(file, Yaml, TestContext.Current.CancellationToken);
        return file;
    }

    private Task<int> Run(Api api, params string[] args) => CommandTable.Run(args, name => name == "AW_SINDRI_HOME" ? _home.Path : null, TimeProvider.System, services =>
    {
        var up = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
        _ = services.Replace(ServiceDescriptor.Singleton<IControlPlaneProbe>(up))
            .Replace(ServiceDescriptor.Singleton<HttpMessageHandler>(api))
            .Replace(ServiceDescriptor.Singleton<IHumanTokenStore>(InMemoryHumanTokenStore.WithToken()));
    });

    private sealed class Api(string body) : HttpMessageHandler
    {
        public string? Sent { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent = request.Content is null ? Sent : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
