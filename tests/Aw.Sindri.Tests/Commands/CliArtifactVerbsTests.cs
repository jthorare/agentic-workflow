using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.AttachArtifact;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'sindri artifact attach': reads the files, posts them once to serve and prints what was posted. It never starts serve.</summary>
[Lane(TestLane.Unit)]
public sealed class CliArtifactVerbsTests : IDisposable
{
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private readonly string _dir = Directory.CreateTempSubdirectory("aw-artifact-verbs").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task Attach_sends_the_files_base64_and_prints_each_proof()
    {
        var path = Path.Combine(_dir, "flow.svg");
        await File.WriteAllTextAsync(path, "<svg/>", Token);
        var api = Api(posted: true);
        var launches = new List<bool>();

        var code = await Verbs(api, launches).Run(["attach", "--pr", "42", "--repo", "acme/widgets", path], Token);

        Assert.Equal(0, code);
        Assert.Contains("proofs posted: https://github.com/acme/widgets/pull/42", _out.ToString(), StringComparison.Ordinal);
        Assert.Contains("flow.svg (svg, 6 bytes", _out.ToString(), StringComparison.Ordinal);
        var call = Assert.Single(api.Calls);
        Assert.Equal(("POST", "/sindri/artifacts/attach"), (call.Method, call.Path));
        var body = JsonDocument.Parse(call.Body!).RootElement;
        Assert.Equal("42", body.GetProperty("pr").GetString());
        Assert.Equal("acme/widgets", body.GetProperty("repo").GetString());
        Assert.Equal("flow.svg", body.GetProperty("files")[0].GetProperty("name").GetString());
        Assert.Equal(Convert.ToBase64String("<svg/>"u8), body.GetProperty("files")[0].GetProperty("contentBase64").GetString());
        Assert.Equal([false], launches);
    }

    [Fact]
    public async Task An_already_posted_set_says_so_and_json_prints_the_answer()
    {
        var path = Path.Combine(_dir, "a.png");
        await File.WriteAllBytesAsync(path, [1], Token);

        var text = await Verbs(Api(posted: false)).Run(["attach", "--pr", "https://github.com/acme/widgets/pull/42", path], Token);
        var json = await Verbs(Api(posted: false)).Run(["attach", path, "--json", "--pr", "42"], Token);

        Assert.Equal((0, 0), (text, json));
        Assert.Contains("proofs already posted: ", _out.ToString(), StringComparison.Ordinal);
        Assert.Contains("\"posted\":false", _out.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bad_arguments_and_a_missing_file_exit_2_and_post_nothing()
    {
        var api = Api(posted: true);

        Assert.Equal(2, await Verbs(api).Run(["attach"], Token));
        Assert.Equal(2, await Verbs(api).Run(["attach", "--pr", "42"], Token));
        Assert.Equal(2, await Verbs(api).Run(["attach", "--bogus", "x.png"], Token));
        Assert.Equal(2, await Verbs(api).Run(["attach", "--pr", "42", Path.Combine(_dir, "missing.png")], Token));
        Assert.Empty(api.Calls);
        Assert.Contains("artifact attach --pr <number|link>", _error.ToString(), StringComparison.Ordinal);
    }

    private static RoutedApi Api(bool posted) =>
        new RoutedApi().OnPost("/sindri/artifacts/attach", HttpStatusCode.OK,
            new AttachArtifactResponse("https://github.com/acme/widgets/pull/42", "sindri-artifact:abc", posted, [new AttachedProof("flow.svg", "svg", 6, new string('f', 64), Inlined: true)]));

    private ArtifactVerbs Verbs(RoutedApi api, List<bool>? launches = null)
    {
        var client = new ControlPlaneClient(_probe, SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: true, Prover: false, Launch: null), InMemoryHumanTokenStore.WithToken(), _ => ValueTask.FromResult((RepoName?)null)), handler: api);
        return new ArtifactVerbs(client, new Output(_out, _error, SliceHarness.Json), (launch, _) =>
        {
            launches?.Add(launch);
            return Task.FromResult<Error?>(null);
        });
    }
}
