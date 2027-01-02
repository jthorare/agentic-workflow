using Aw.Sindri.Client;
using Aw.Sindri.Cli.Commands;
using System.Net;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Mate;

/// <summary>'sindri mate say' (issue 5668) exits 0 only when the text was typed for sure.</summary>
[Lane(TestLane.Unit)]
public sealed class MateSayVerbTests
{
    [Theory]
    [InlineData("delivered", 0)]
    [InlineData("sent", 0)]
    [InlineData("uncertain", 1)]
    public async Task It_exits_zero_only_for_a_typed_text(string outcome, int expected)
    {
        var (exit, output, errors) = await Say("{\"id\":\"0193f000-0000-7000-8000-000000000001\",\"outcome\":\"" + outcome + "\"}");

        Assert.Equal(expected, exit);
        Assert.Contains(outcome, output, StringComparison.Ordinal);
        Assert.Equal(expected == 1, (output + errors).Contains("before you send it again", StringComparison.Ordinal));
    }

    // why: each run makes a new id, so running it again could type the text twice
    [Fact]
    public async Task A_lost_answer_says_that_the_text_may_have_arrived()
    {
        var (exit, _, errors) = await Say(answer: null);

        Assert.Equal(1, exit);
        Assert.Contains("before you send it again", errors, StringComparison.Ordinal);
    }

    private static async Task<(int Exit, string Output, string Errors)> Say(string? answer)
    {
        using var api = new Chat(answer);
        var found = (new ControlEndpoint(new Uri("http://127.0.0.1:1/"), 1, 1), new Ping(1, 1));
        using var client = new ControlPlaneClient(new FakeControlPlaneProbe { Answer = found }, SliceHarness.Json, handler: api);
        await using var stdout = new StringWriter();
        await using var stderr = new StringWriter();
        var exit = await new MateSayVerb(client, new Output(stdout, stderr, SliceHarness.Json), static (_, _) => Task.FromResult<Kernel.Error?>(null)).Run(["push it"], TestContext.Current.CancellationToken);
        return (exit, stdout.ToString(), stderr.ToString());
    }

    // One conversation; a null answer is a connection that breaks during the send.
    private sealed class Chat(string? answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Method == HttpMethod.Get ? """{"conversation":"a","state":"idle","messages":[],"earlier":false,"more":false,"continues":false}""" : answer ?? throw new HttpRequestException("connection reset");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
