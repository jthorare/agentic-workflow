using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>#6561: with the code index off the server's health says 'off' for each repo, and the card says off, not a fault.</summary>
[Lane(TestLane.Unit)]
public sealed class CodeIndexOffCardTests
{
    private const string Off = """{"repos":[{"repo":"repo","state":"missing","commit":null,"builtAt":null,"layers":[],"counts":null}],"health":[{"repo":"repo","state":"off","embeddingsPercent":null,"waiting":null}]}""";

    [Fact]
    public async Task A_repo_with_the_code_index_off_reads_off()
    {
        var server = new FakeSindriApi { CodeIndexStatusAnswer = new RouteAnswer(HttpStatusCode.OK, Off) };
        var card = new CodeIndexCardViewModel(server, new FakeTimeProvider(A.Noon));

        await card.Refresh(new Uri("http://127.0.0.1:7410/"), TestContext.Current.CancellationToken);

        Assert.Equal("off", card.Word, StringComparer.Ordinal);
        Assert.Equal("repo: off", Assert.Single(card.Lines).Text);
    }

    [Fact]
    public async Task A_server_that_sends_no_health_shows_the_repos_own_state()
    {
        const string noHealth = """{"repos":[{"repo":"repo","state":"missing","commit":null,"builtAt":null,"layers":[],"counts":null}]}""";
        var server = new FakeSindriApi { CodeIndexStatusAnswer = new RouteAnswer(HttpStatusCode.OK, noHealth) };
        var card = new CodeIndexCardViewModel(server, new FakeTimeProvider(A.Noon));

        await card.Refresh(new Uri("http://127.0.0.1:7410/"), TestContext.Current.CancellationToken);

        Assert.Equal("repo: no index yet", Assert.Single(card.Lines).Text);
    }
}
