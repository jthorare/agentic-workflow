using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.HomeRoutes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>
/// The Home routes' goldens (home spec §8, S0): 'GET /sindri/home' over the §4.2 example rows of tests/fixtures/home/rows.json, an empty view, a page after a cursor and the snoozed read,
/// a session of repo demo that sees no row of repo other, 'GET /sindri/home/rows/{id}' for a percent-encoded id, an unknown id and a repo-less row read as a session,
/// the read of a decision with its ask and 'POST /sindri/home/rows/{id}/act' (issue 5251),
/// 'GET /sindri/home/done' with a row done inside the 7 days and one outside, and 'GET /sindri/home/rank/{id}' for the meta row and an unknown id. The view is an in-memory one the host serves, so the goldens do not depend on a projector.
/// </summary>
internal static class HomeScenarios
{
    private const string ActSlug = "home-rows-id-act";
    private const string Decision = "need:meta:default/q7";

    private const string NoMeta = "aw-meta is not on the PATH (set AW_SINDRI_AW_META or install aw-meta)";

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } =
    [
        ("home", "fixture"), ("home", "empty"), ("home", "after-cursor"), ("home", "snoozed"),
        ("home", "session-repo"),
        ("home-rows-id", "row-by-id-encoded"), ("home-rows-id", "unknown-row-404"), ("home-rows-id", "session-dm-no-body"), ("home-rows-id", "decision"), ("home-rows-id", "decision-session-fenced"),
        (ActSlug, "clarified"), (ActSlug, "cannot-answer"), (ActSlug, "no-version"), (ActSlug, "evidence-moved"), (ActSlug, "session-refused"),
        ("home-done", "done-list"),
        ("home-rank-id", "rank-explain"), ("home-rank-id", "unknown-row-404"),
    ];

    // The scenarios whose view holds the decision (issue 5251).
    private static readonly HashSet<string> _decisions = new(StringComparer.Ordinal) { "decision", "decision-session-fenced", "clarified", "cannot-answer", "no-version", "evidence-moved", "session-refused" };

    // A question a lane asked through aw-meta: its version is the time it was asked, so the goldens hold no ledger sequence.
    private static HomeRow DecisionRow() => HomeFixture.Row(Decision, position: 9) with
    {
        Title = "Which port should the second instance use?",
        Decision = new HomeDecision("meta:default/q7", "0123456789abcdef", new HomeDecisionFacts(Version: "1790000000"), [new HomeSurface("aw-meta-owner", "q7")], [], HomeUrgency.Blocking, "Answer the lane's question"),
    };

    /// <summary>Whether <paramref name="slug"/> and <paramref name="scenario"/> belong to this class.</summary>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Starts the scenario's host: the item profile, serving the scenario's view.</summary>
    /// <param name="scenario">The scenario.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The started host.</returns>
    public static Task<GoldenHost> Start(string scenario, CancellationToken ct)
    {
        var view = scenario == "empty" ? new InMemoryHomeView() : HomeFixture.View();
        if (_decisions.Contains(scenario))
        {
            view.Put(DecisionRow());
        }

        if (scenario == "snoozed")
        {
            view.Put(HomeFixture.Row("gh:review:jthorare/agentic-workflow#3200", position: 7, state: HomeState.Snoozed));
        }

        if (scenario == "session-repo")
        {
            view.Put(HomeFixture.Row("gh:review:jthorare/other#3300", position: 7, repo: "other"));
        }

        if (scenario == "done-list")
        {
            view.Put(HomeFixture.Row("gh:review:jthorare/agentic-workflow#3210", position: 8, state: HomeState.Done));   // done at 2026-11-12T09:00, after the host clock's epoch: kept
            view.Put(HomeFixture.Row("gh:review:jthorare/agentic-workflow#3211", position: 9, state: HomeState.Done) with { DoneAt = KnownInstants.Epoch.AddDays(-30) });   // past the 7 days: left out
        }

        return GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, extra: services =>
        {
            _ = services.RemoveAll<IHomeViewReader>();
            _ = services.AddSingleton<IHomeViewReader>(view);
            FixSources(services);
        });
    }

    // Four sources read and two that are not set up, as on a box without aw-meta. Whether the host's scheduler ran a collector before the read must not show, so a collector that runs writes what is already here:
    // aw-meta is missing for 'home-lanes' too, and the decision collector has no source.
    private static void FixSources(IServiceCollection services)
    {
        _ = services.RemoveAll<IHomeDecisionSource>();
        _ = services.RemoveAll<IMetaTeamReader>();
        _ = services.AddSingleton<IMetaTeamReader>(new FakeMetaTeamReader(MetaTeamRead.NoTeam(NoMeta)));
        _ = services.RemoveAll<IMetaOwnerAnswerer>();
        _ = services.AddSingleton<IMetaOwnerAnswerer>(new FakeMetaOwnerAnswerer { Failure = SindriErrors.HomeActionRefused.With("aw-meta is not on the PATH; nothing was recorded") });   // why: a golden never runs the box's real aw-meta
        _ = services.RemoveAll<HomeSourceBoard>();
        _ = services.AddSingleton(static provider =>
        {
            var board = new HomeSourceBoard(provider.GetRequiredService<TimeProvider>());
            board.Record(new HomeSourceRead("home-runs", Ok: true));
            board.Record(new HomeSourceRead("workflow-questions", Ok: true));
            board.Record(new HomeSourceRead("skill-sessions", Ok: true));
            board.Record(new HomeSourceRead("reviews", Ok: true));
            board.Record(new HomeSourceRead("home-lanes", Ok: false, NoMeta) { NotSetUp = true });
            board.Record(new HomeSourceRead("aw-meta-owner", Ok: false, NoMeta) { NotSetUp = true });
            return board;
        });
    }

    /// <summary>Runs the scenario against <paramref name="host"/> and returns the body to compare.</summary>
    public static async Task<string> Body(GoldenHost host, string slug, string scenario, CancellationToken ct)
    {
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        var human = ItemScenarios.Human(host);
        if (slug == ActSlug)
        {
            return await Act(host, scenario);
        }

        var request = (slug, scenario) switch
        {
            ("home", "after-cursor") => Get($"/sindri/home?after={Uri.EscapeDataString(HomeFixture.Ready3099)}&limit=2", human),
            ("home", "snoozed") => Get("/sindri/home?snoozed=1", human),
            ("home", "session-repo") => Get("/sindri/home", ItemScenarios.Session("demo")),
            ("home", _) => Get("/sindri/home", human),
            ("home-done", _) => Get("/sindri/home/done", human),
            ("home-rank-id", "rank-explain") => Get($"/sindri/home/rank/{HomeRowId.From(HomeFixture.Meta).PathSegment()}", human),
            ("home-rank-id", _) => Get($"/sindri/home/rank/{HomeRowId.From("gh:review:jthorare/agentic-workflow#999").PathSegment()}", human),
            (_, "decision") => Get(DecisionRoute, human),
            (_, "decision-session-fenced") => Get(DecisionRoute, ItemScenarios.Session("demo")),
            (_, "row-by-id-encoded") => Get($"/sindri/home/rows/{HomeRowId.From(HomeFixture.Review).PathSegment()}", human),
            (_, "unknown-row-404") => Get($"/sindri/home/rows/{HomeRowId.From("gh:review:jthorare/agentic-workflow#999").PathSegment()}", human),
            _ => Get($"/sindri/home/rows/{HomeRowId.From(HomeFixture.Dm).PathSegment()}", ItemScenarios.Session("demo")),
        };
        return (await host.Http.Ask(request)).Body;
    }

    private static string DecisionRoute => $"/sindri/home/rows/{HomeRowId.From(Decision).PathSegment()}";

    // Reads the decision as the owner does and sends its versions back with the act, unless the scenario is about sending others.
    private static async Task<string> Act(GoldenHost host, string scenario)
    {
        var human = ItemScenarios.Human(host);
        string readBody;
        using (AsHuman())   // why: a session run reads the decision as the owner: a launched session's repo header (the fixture map's) doesn't name the decision's repo, so the session's own read has no ask
        {
            readBody = (await host.Http.Ask(Get(DecisionRoute, ItemScenarios.Human(host)))).Body;
        }

        var read = JsonNode.Parse(readBody)!;   // why: the view holds the decision
        var expect = read["ask"]!["expect"]!.DeepClone().AsObject();   // why: a decision has an ask
        if (scenario == "evidence-moved")
        {
            expect["evidence"] = "0000000000000000";
        }

        var body = new JsonObject { ["action"] = scenario == "cannot-answer" ? "choose" : "clarify", ["text"] = "Is 7480 taken?" };
        if (scenario != "no-version")
        {
            body["expect"] = expect;
        }

        return (await host.Http.Ask(Post(DecisionRoute + "/act", body.ToJsonString(), scenario == "session-refused" ? ItemScenarios.Session("demo") : human))).Body;
    }
}
