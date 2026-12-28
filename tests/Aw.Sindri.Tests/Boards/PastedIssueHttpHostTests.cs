using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Jobs;
using Aw.Sindri.Tests.Mcp;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The add box over the real host (issue 5952): looking an issue up must not hold the command gate, or a slow GitHub makes every other command fail with SND-API-009.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
[Lane(TestLane.Integration)]
public sealed class PastedIssueHttpHostTests
{
    [Fact(Timeout = 60_000)]
    public async Task Pasting_an_issue_key_adds_its_card_while_another_command_holds_the_command_gate()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct, more: SlowRebuildViewStore.Register);   // why: the state a loaded box shows right after start (#5771)
        var made = await host.Http.Ask(Post("/sindri/boards", """{"name":"Sprint"}""", JobHost.Human(host)));
        Assert.True(made.Status == HttpStatusCode.OK, made.Body);
        await ViewScenarios.CatchUp(host, ct);
        using var board = JsonDocument.Parse(made.Body);
        var id = board.RootElement.GetProperty("board").GetProperty("id").GetString();
        using var held = await host.App.Services.GetRequiredService<ICommandGate>().Enter(ct);
        Assert.NotNull(held);

        var added = await host.Http.Ask(Post("/sindri/board-cards", $$"""{"board":"{{id}}","title":"ZZ-9","titleMayNameIssue":true}""", JobHost.Human(host)));

        Assert.True(added.Status == HttpStatusCode.OK, added.Body);
        using var card = JsonDocument.Parse(added.Body);
        Assert.Equal("ZZ-9", card.RootElement.GetProperty("card").GetProperty("issueKey").GetString());
    }
}
