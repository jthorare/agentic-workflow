using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Home;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The Home read of the fake (home spec §8): the first page and one answer per cursor, from the server's goldens.</summary>
internal sealed partial class FakeSindriApi
{
    private readonly List<string?> _homeReads = [];
    private readonly List<string?> _homeMinionReads = [];

    /// <summary>GET /sindri/home's answer for the first page.</summary>
    public RouteAnswer HomeFirstPage { get; set; } = RouteAnswer.Api("home", "fixture");

    /// <summary>GET /sindri/home?after='s answer per cursor (an unknown cursor starts at the first page, matching HomePaging.Page).</summary>
    public Dictionary<string, RouteAnswer> HomePagesAfter { get; } = new(StringComparer.Ordinal);

    /// <summary>The cursor of every Home read received, in order: null for a first page.</summary>
    public IReadOnlyList<string?> HomeReads { get { lock (_gate) { return [.. _homeReads]; } } }

    /// <summary>GET /sindri/home?channel=minion's answer for the first page (no minion rows by default).</summary>
    public RouteAnswer HomeMinionFirstPage { get; set; } = RouteAnswer.Api("home", "empty");

    /// <summary>GET /sindri/home?channel=minion&amp;after='s answer per cursor (an unknown cursor starts at the first page, matching HomePaging.Page).</summary>
    public Dictionary<string, RouteAnswer> HomeMinionPagesAfter { get; } = new(StringComparer.Ordinal);

    /// <summary>The cursor of every minion Home read received, in order: null for a first page.</summary>
    public IReadOnlyList<string?> HomeMinionReads { get { lock (_gate) { return [.. _homeMinionReads]; } } }

    /// <summary>When set, each Home read awaits this task before returning, keeping the answer that was configured when the read started.</summary>
    public Func<string?, Task>? BeforeHome { get; set; }

    /// <summary>The same for each minion Home read.</summary>
    public Func<string?, Task>? BeforeHomeMinion { get; set; }

    /// <summary>The answer for one owner Home page.</summary>
    /// <param name="after">The cursor, or null for the first page.</param>
    /// <returns>The answer.</returns>
    public RouteAnswer HomeAnswer(string? after) => after is null ? HomeFirstPage : HomePagesAfter.GetValueOrDefault(after, HomeFirstPage);

    /// <summary>The answer for one minion Home page.</summary>
    /// <param name="after">The cursor, or null for the first page.</param>
    /// <returns>The answer.</returns>
    public RouteAnswer HomeMinionAnswer(string? after) => after is null ? HomeMinionFirstPage : HomeMinionPagesAfter.GetValueOrDefault(after, HomeMinionFirstPage);

    public Task<Result<HomeView>> HomeMinion(Uri api, string? after, CancellationToken cancellationToken) => HomeMinion(api, after, sequence: null, cancellationToken);

    internal async Task<Result<HomeView>> HomeMinion(Uri api, string? after, long? sequence, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _homeMinionReads.Add(after);
        }

        var answer = HomeMinionAnswer(after);
        if (BeforeHomeMinion is { } wait)
        {
            await wait(after).WaitAsync(cancellationToken);
        }

        return await View<HomeView>(api, SindriApiClient.HomePath + "?channel=minion", answer, sequence, gate: null, cancellationToken);
    }

    public Task<Result<HomeView>> Home(Uri api, string? after, CancellationToken cancellationToken) => Home(api, after, sequence: null, cancellationToken);

    internal async Task<Result<HomeView>> Home(Uri api, string? after, long? sequence, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _homeReads.Add(after);
        }

        var answer = HomeAnswer(after);
        if (BeforeHome is { } wait)
        {
            await wait(after).WaitAsync(cancellationToken);
        }

        return await View<HomeView>(api, SindriApiClient.HomePath, answer, sequence, gate: null, cancellationToken);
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
