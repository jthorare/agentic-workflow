using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>
/// The body the phone sends to wake a card's agent, against tests/fixtures/phone-wake. Sindri's tests post the same files through the real wake route
/// (`PhoneWakeRouteTests`), so neither side can change the shape alone.
/// </summary>
[Trait("Lane", "unit")]
public sealed class CardWakeBodyTests
{
    [Theory]
    [InlineData("first.json", "none", "none", 0, "fix the red check")]
    [InlineData("running.json", "working", "mate", 1, "run the tests too")]
    public async Task The_body_is_the_one_Sindri_is_tested_with(string fixture, string state, string occupant, int generation, string text)
    {
        var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var talk = new CardTalk(api, static () => RemoteSindri.Address(5000), "card_1", clock);
        sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat(state: state, occupant: occupant, generation: generation)));
        sindri.On(SeatJson.Wake, SeatJson.Woke("delivered"));
        await talk.Read();
        talk.Draft = text;

        await talk.Send.Run().WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken);

        var sent = JsonNode.Parse(Assert.Single(sindri.Sent))!.AsObject();
        (sent["requestId"], sent["card"]) = ("<id>", "<card>");
        var kept = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "PhoneWake", fixture), TestContext.Current.CancellationToken));
        Assert.True(JsonNode.DeepEquals(kept, sent), sent.ToJsonString());
    }
}
