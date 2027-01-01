using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A decision row carries its decision, so Needs You is one read; the list of decisions is read only for a Sindri that doesn't send it.</summary>
[Trait("Lane", "unit")]
public sealed class NeedsYouOneReadTests : IDisposable
{
    private const string AsOf = """{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}""";
    private const string List = "GET /sindri/decisions";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly NeedsYouViewModel _tab;

    public NeedsYouOneReadTests()
    {
        _http = new HttpClient(_sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        _tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), clock);
        _sindri.On(List, Waits.NoDecisions);
        _sindri.On(Waits.Answer("DEC-1"), """{"commandId":"c1","sequence":2}""");
    }

    public void Dispose()
    {
        _http.Dispose();
        _sindri.Dispose();
    }

    [Fact]
    public async Task A_row_that_carries_its_decision_is_the_only_read()
    {
        Serves(Joined("DEC-1"));

        await _tab.Load();

        Assert.Equal([Waits.Rows], _sindri.Calls, StringComparer.Ordinal);
        var card = Assert.Single(_tab.Cards);
        Assert.Equal("Push?", card.Question);
        Assert.Equal(["Decline", "Approve"], card.Choices.Select(static c => c.Label), StringComparer.Ordinal);
    }

    // The list of decisions can be of another moment than the rows; here it doesn't hold the new one yet.
    [Fact]
    public async Task A_new_approval_has_its_buttons_and_they_answer_it()
    {
        Serves();
        await _tab.Load();
        Serves(Joined("DEC-1"));

        await _tab.Load();
        await Assert.Single(_tab.Cards).Choices[1].Send.Run();

        Assert.Contains(Waits.Answer("DEC-1"), _sindri.Calls, StringComparer.Ordinal);
        Assert.Contains("\"choice\":\"accept\"", Assert.Single(_sindri.Bodies), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_row_without_its_decision_gets_it_from_the_list_read_after_the_rows()
    {
        Serves(Waits.Row("DEC-1", risky: true));
        _sindri.On(List, $$"""{"decisions":[{{Waits.Decision("DEC-1")}}],"empty":null,"asOf":{{AsOf}}}""");
        var held = _sindri.Hold(Waits.Rows);

        var loading = _tab.Load();

        Assert.Equal([Waits.Rows], _sindri.Calls, StringComparer.Ordinal);
        held.SetResult();
        await loading;
        Assert.Equal([Waits.Rows, List], _sindri.Calls, StringComparer.Ordinal);
        var card = Assert.Single(_tab.Cards);
        Assert.Equal("Push?", card.Question);
        Assert.Equal(["Decline", "Approve"], card.Choices.Select(static c => c.Label), StringComparer.Ordinal);
    }

    // Answered on the computer while the row is still listed: Sindri sends the row without its decision.
    [Fact]
    public async Task A_decision_answered_on_the_computer_loses_its_buttons_and_an_old_one_sends_nothing()
    {
        Serves(Joined("DEC-1"));
        await _tab.Load();
        var old = Assert.Single(_tab.Cards).Choices[1];

        Serves(Waits.Row("DEC-1", risky: true));
        await _tab.Load();

        Assert.Empty(Assert.Single(_tab.Cards).Choices);
        await old.Send.Run();
        Assert.DoesNotContain(Waits.Answer("DEC-1"), _sindri.Calls, StringComparer.Ordinal);
        Assert.Equal(PhoneLabels.CardGone, _tab.Refused.Text);
    }

    private void Serves(params string[] rows) => _sindri.On(Waits.Rows, $$"""{"rows":[{{string.Join(',', rows)}}],"empty":null,"asOf":{{AsOf}}}""");

    private static string Joined(string id) => Waits.Row(id, risky: true)[..^1] + $$$"""
        ,"decision":{"id":"{{{id}}}","question":"Push?","filedBy":"session:cli","recommended":"accept","options":[
        {"id":"accept","label":"Approve","rejectLike":false,"cli":"x"},{"id":"decline","label":"Decline","rejectLike":true,"cli":"y"}]}}
        """;
}
