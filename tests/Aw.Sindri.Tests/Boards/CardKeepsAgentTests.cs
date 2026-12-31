using System.Net;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Jobs;
using Aw.Sindri.Tests.StartSession;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A card keeps the agent picked for it before any start (issue 7014): its next plain Start takes that one.</summary>
public sealed class CardKeepsAgentTests
{
    private const string Details = "/sindri/board-cards/details";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task The_shipped_route_keeps_an_offered_agent_and_refuses_another()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct, more: static services => services.Replace(ServiceDescriptor.Singleton<IStartChecks>(new FakeStartChecks())));
        var human = JobHost.Human(host);
        var board = Id(await Asked("/sindri/boards", """{"name":"Trailhead"}"""), "board");
        var card = Id(await Asked("/sindri/board-cards", $$"""{"board":"{{board}}","title":"Plan the route"}"""), "card");

        var kept = await host.Http.Ask(Post(Details, $$"""{"card":"{{card}}","agent":"codex"}""", human));
        await ViewScenarios.CatchUp(host, ct);
        var refused = await host.Http.Ask(Post(Details, $$"""{"card":"{{card}}","agent":"nobody"}""", human));
        var read = JsonDocument.Parse((await host.Http.Ask(Get($"/sindri/board-cards/{card}", human))).Body).RootElement;

        Assert.Equal(HttpStatusCode.OK, kept.Status);
        Assert.Contains("SND-CLI-003", refused.Body, StringComparison.Ordinal);
        var marked = Assert.Single(read.GetProperty("agent").GetProperty("choices").EnumerateArray(), static c => c.GetProperty("picked").GetBoolean());
        Assert.Equal("codex", marked.GetProperty("id").GetString());

        async Task<string> Asked(string route, string body)
        {
            var answer = await host.Http.Ask(Post(route, body, human));
            Assert.True(answer.Status == HttpStatusCode.OK, answer.Body);
            await ViewScenarios.CatchUp(host, ct);
            return answer.Body;
        }
    }

    // a stored agent of another kind would keep the ended conversation from coming back
    [Theory, Trait("Lane", "unit")]
    [InlineData(true, null)]
    [InlineData(false, "not signed in")]
    public async Task A_card_that_offers_no_such_choice_stays_as_it_is(bool resumable, string? missing)
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var card = (await new UpsertBoardCardService(h.Cards(), h.Boards.Slice.Callers).Handle(new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Plan the route", LocalKey: "kept"), Token)).Value.Card.Id;
        await h.Boards.CatchUp();
        var seat = new CardAgentSeat(Generation: 0, "none", "ended", "wake", resumable, Queued: 0, []) { Choices = resumable ? null : [new CardSeatChoice(AgentId.From("codex"), "Codex", Picked: false, missing)] };

        var answer = await new SetBoardCardDetailsService(h.Cards(), h.Boards.Slice.Callers, h.Cards(), new Fixed(seat)).Handle(new SetBoardCardDetailsRequest(card.Value, Notes: "bring a map", Agent: "codex"), Token);
        await h.Boards.CatchUp();
        var after = (await h.Cards().Get(card, Token)).Value!.Card;

        Assert.Equal("SND-CLI-003", answer.Error.Code);
        Assert.Contains(missing ?? "already has", answer.Error.Message, StringComparison.Ordinal);
        Assert.Equal((null, null), (after.Agent, after.Notes));
    }

    private static string Id(string body, string of) => JsonDocument.Parse(body).RootElement.GetProperty(of).GetProperty("id").GetString()!;

    private sealed class Fixed(CardAgentSeat seat) : ICardSeats
    {
        public ValueTask<Result<CardAgentSeat>> Read(BoardCardDetail card, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(seat));
    }
}
