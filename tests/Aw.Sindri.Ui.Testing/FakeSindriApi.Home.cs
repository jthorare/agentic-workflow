using Aw.Kernel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Home;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The Home read of the fake (home spec §8): the first page and one answer per cursor, from the server's goldens.</summary>
internal sealed partial class FakeSindriApi
{
    private readonly List<string?> _homeReads = [];

    /// <summary>GET /sindri/home's answer for the first page.</summary>
    public RouteAnswer HomeFirstPage { get; set; } = RouteAnswer.Api("home", "fixture");

    /// <summary>GET /sindri/home?after='s answer per cursor (a cursor without one gets the empty page).</summary>
    public Dictionary<string, RouteAnswer> HomePagesAfter { get; } = new(StringComparer.Ordinal);

    /// <summary>The cursor of every Home read received, in order: null for a first page.</summary>
    public IReadOnlyList<string?> HomeReads { get { lock (_gate) { return [.. _homeReads]; } } }

    /// <summary>GET /sindri/home?channel=minion's answer for the first page (no minion rows by default).</summary>
    public RouteAnswer HomeMinionFirstPage { get; set; } = RouteAnswer.Api("home", "empty");

    public Task<Result<HomeView>> HomeMinion(Uri api, string? after, CancellationToken cancellationToken) =>
        View<HomeView>(api, SindriApiClient.HomePath + "?channel=minion", HomeMinionFirstPage, sequence: null, gate: null, cancellationToken);

    public Task<Result<HomeView>> Home(Uri api, string? after, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _homeReads.Add(after);
        }

        var answer = after is null ? HomeFirstPage : HomePagesAfter.GetValueOrDefault(after, RouteAnswer.Api("home", "empty"));
        return View<HomeView>(api, SindriApiClient.HomePath, answer, sequence: null, gate: null, cancellationToken);
    }

    private readonly List<(string Id, DecisionActBody Body)> _decisionActs = [];

    public RouteAnswer HomeRowAnswer { get; set; } = RouteAnswer.Api("home-rows-id", "decision");

    /// <summary>One row's own answer; a row with none answers <see cref="HomeRowAnswer"/>.</summary>
    public Dictionary<string, RouteAnswer> HomeRowAnswers { get; } = new(StringComparer.Ordinal);

    public RouteAnswer DecisionActAnswer { get; set; } = RouteAnswer.Api("home-rows-id-act", "clarified");

    /// <summary>Holds an act until it is completed.</summary>
    public TaskCompletionSource? DecisionActGate { get; set; }

    public IReadOnlyList<(string Id, DecisionActBody Body)> DecisionActs { get { lock (_gate) { return [.. _decisionActs]; } } }

    public Task<Result<HomeRowOne>> HomeRow(Uri api, string id, CancellationToken cancellationToken) =>
        View<HomeRowOne>(api, SindriApiClient.HomePath + "/rows/" + Uri.EscapeDataString(id), HomeRowAnswers.GetValueOrDefault(id, HomeRowAnswer), sequence: null, gate: null, cancellationToken);

    public Task<Result<DecisionActedView>> ActOnDecision(Uri api, string id, DecisionActBody body, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _decisionActs.Add((id, body));
        }

        return View<DecisionActedView>(api, SindriApiClient.HomePath + "/rows/" + Uri.EscapeDataString(id) + "/act", DecisionActAnswer, sequence: null, gate: DecisionActGate, cancellationToken);
    }
}
