using System.Net;
using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Instructions;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Api;

/// <summary>The app's two calls to /sindri/instructions, as the server takes them.</summary>
[Lane(TestLane.Unit)]
public sealed class SindriApiClientInstructionsTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SindriApiClient Client(Canned canned) => new(new HttpClient(canned), new InMemoryHumanToken(A.HumanToken), TimeProvider.System);

    [Fact]
    public async Task A_read_names_the_board_and_takes_both_texts()
    {
        var canned = new Canned("{\"all\":\"One.\",\"board\":\"Two.\"}");

        var read = await Client(canned).StandingInstructions(_api, "brd 1", Token);

        Assert.Equal("/sindri/instructions?board=brd%201", canned.Seen);
        Assert.Equal(("One.", "Two."), (read.Value.All, read.Value.Board));
    }

    [Fact]
    public async Task A_write_posts_the_text_and_the_board()
    {
        var canned = new Canned("{\"board\":\"brd_1\",\"characters\":4}");

        var written = await Client(canned).SetStandingInstructions(_api, new StandingTextBody("One.", "brd_1"), Token);

        Assert.Equal("/sindri/instructions", canned.Seen);
        Assert.Equal("{\"text\":\"One.\",\"board\":\"brd_1\"}", canned.Body);
        Assert.Equal(4, written.Value.Characters);
    }

    [Fact]
    public async Task The_three_answers_Sindri_serves_are_read()
    {
        var read = await Client(new Canned(RouteAnswer.Api("instructions", "read").Body)).StandingInstructions(_api, board: null, Token);
        var written = await Client(new Canned(RouteAnswer.Api("instructions", "written").Body)).SetStandingInstructions(_api, new StandingTextBody("One."), Token);
        var stale = await Client(new Canned(RouteAnswer.Problem("instructions", "stale").Body, HttpStatusCode.Conflict))
            .SetStandingInstructions(_api, new StandingTextBody("One.", BaseVersion: "0"), Token);

        Assert.Equal(("67ae509e29558360", "e3b0c44298fc1c14"), (read.Value.AllVersion, read.Value.BoardVersion));
        Assert.Equal("67ae509e29558360", written.Value.Version);
        Assert.Equal(("Write plain English.", "67ae509e29558360"), StandingRefusal.Of(stale.Error));
    }

    private sealed class Canned(string answer, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public string Seen { get; private set; } = string.Empty;

        public string Body { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen = request.RequestUri!.PathAndQuery; // why: HttpClient always sets the URI
            Body = request.Content is { } content ? await content.ReadAsStringAsync(cancellationToken) : string.Empty;
            return new HttpResponseMessage(status) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        }
    }
}
