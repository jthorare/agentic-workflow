using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Mate;

/// <summary>'sindri mate ask' and 'sindri mate answer' (issue 6109), the verbs the command list names.</summary>
[Lane(TestLane.Unit)]
public sealed class MateAskVerbTests
{
    private const string Id = "0193f000-0000-7000-8000-000000000001";

    [Theory]
    [InlineData("answered", "\"The API board.\"", 0)]
    [InlineData("waiting", "null", 1)]
    public async Task Ask_exits_zero_only_with_an_answer(string status, string answer, int expected)
    {
        var (exit, output, _) = await Run(View(status, answer), "ask", "crd_0123456789abcdef", "Which board?", "--id", Id);

        Assert.Equal(expected, exit);
        Assert.Contains("POST /sindri/mate/asks\n", output, StringComparison.Ordinal);
        Assert.Contains(Id, output, StringComparison.Ordinal);
        Assert.Equal(expected == 1, output.Contains("--id " + Id, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Answer_exits_zero_when_recorded()
    {
        var (exit, output, _) = await Run(View("answered", "\"The API board.\""), "answer", Id, "The API board.");

        Assert.Equal(0, exit);
        Assert.Contains("POST /sindri/mate/asks/" + Id + "/answer", output, StringComparison.Ordinal);
        Assert.Contains("answered", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ask", "crd_0123456789abcdef")]
    [InlineData("answer", Id)]
    public async Task A_missing_text_is_refused(string verb, string first)
    {
        var (exit, _, errors) = await Run(View("waiting", "null"), verb, first);

        Assert.Equal(2, exit);
        Assert.Contains("usage: sindri mate " + verb, errors, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "")]
    [InlineData(false, "?fence=1")]
    public async Task Piped_output_asks_for_fenced_text(bool terminal, string query)
    {
        var (_, output, _) = await Run(View("answered", "\"The API board.\""), terminal, "answer", Id, "The API board.");

        Assert.Contains("/answer" + query + "\n", output, StringComparison.Ordinal);
    }

    private static string View(string status, string answer) =>
        $$"""{"id":"{{Id}}","card":"crd_0123456789abcdef","status":"{{status}}","question":"Which board?","askedBy":"human:cli","askedAt":"2026-01-01T00:00:00.0000000Z","delivery":"sent","answer":{{answer}},"answeredBy":null,"timedOut":false}""";

    private static Task<(int Exit, string Output, string Errors)> Run(string answer, params string[] args) => Run(answer, terminal: true, args);

    private static async Task<(int Exit, string Output, string Errors)> Run(string answer, bool terminal, params string[] args)
    {
        using var api = new Answers(answer);
        var found = (new ControlEndpoint(new Uri("http://127.0.0.1:1/"), 1, 1), new Ping(1, 1));
        using var client = new ControlPlaneClient(new FakeControlPlaneProbe { Answer = found }, SliceHarness.Json, handler: api);
        await using var stdout = new StringWriter();
        await using var stderr = new StringWriter();
        var verbs = new MateVerbs(client, new Output(stdout, stderr, SliceHarness.Json), static (_, _) => Task.FromResult<Kernel.Error?>(null), () => terminal);
        var exit = await verbs.Run(args, TestContext.Current.CancellationToken);
        return (exit, api.Calls + stdout, stderr.ToString());
    }

    private sealed class Answers(string body) : HttpMessageHandler
    {
        public string Calls { get; private set; } = string.Empty;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls += request.Method + " " + request.RequestUri!.PathAndQuery + "\n";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
