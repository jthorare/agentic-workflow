using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Mate;

/// <summary>'sindri mate switch' (issue 5696) sends what was named and nothing else.</summary>
[Lane(TestLane.Unit)]
public sealed class MateSwitchVerbTests
{
    [Theory]
    [InlineData("codex --model gpt-5-astra --effort high", "codex", "gpt-5-astra", "high")]
    [InlineData("--effort max", null, null, "max")]
    [InlineData("", null, null, null)]
    public async Task It_sends_what_was_named(string typed, string? provider, string? model, string? effort)
    {
        var (exit, sent) = await Run(typed);

        Assert.Equal(0, exit);
        using var body = System.Text.Json.JsonDocument.Parse(sent!);
        string? Field(string name) => body.RootElement.TryGetProperty(name, out var value) ? value.GetString() : null;
        Assert.Equal((provider, model, effort), (Field("provider"), Field("model"), Field("effort")));
    }

    [Theory]
    [InlineData("codex claude-code")]
    [InlineData("--model")]
    [InlineData("--model --json")]
    [InlineData("--fresh")]
    public async Task A_line_it_cannot_read_sends_nothing(string typed)
    {
        var (exit, sent) = await Run(typed);

        Assert.Equal(2, exit);
        Assert.Null(sent);
    }

    private static async Task<(int Exit, string? Sent)> Run(string typed)
    {
        using var api = new Recorder();
        var found = (new ControlEndpoint(new Uri("http://127.0.0.1:1/"), 1, 1), new Ping(1, 1));
        using var client = new ControlPlaneClient(new FakeControlPlaneProbe { Answer = found }, SliceHarness.Json, handler: api);
        await using var stdout = new StringWriter();
        await using var stderr = new StringWriter();
        var exit = await new MateVerbs(client, new Output(stdout, stderr, SliceHarness.Json), static (_, _) => Task.FromResult<Kernel.Error?>(null))
            .Run(["switch", .. typed.Split(' ', StringSplitOptions.RemoveEmptyEntries)], TestContext.Current.CancellationToken);
        return (exit, api.Sent);
    }

    private sealed class Recorder : HttpMessageHandler
    {
        public string? Sent { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"state":"running","session":"snd-mate","attach":"tmux attach"}""", Encoding.UTF8, "application/json") };
        }
    }
}
