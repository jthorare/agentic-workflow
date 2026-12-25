using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Projects.Cards;
using Aw.Sindri.Core.Projects.Truth;
using Aw.Sindri.Core.Projects.Vocabulary;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.GetProject;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Projects;

namespace Aw.Sindri.Tests.Commands;

/// <summary>CLI project show output for conflict, changes requested and redSince PR states (issue 3720).</summary>
[Lane(TestLane.Unit)]
public sealed class CliProjectTruthTests : IDisposable
{
    private static readonly FakeControlPlaneProbe _probe = FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3));
    private static readonly AsOf _fine = new(7, 7, ProjectedAt: null, Rebuilding: false, Stalled: false);
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    [Fact]
    public async Task Cli_project_show_prints_conflict_changes_requested_and_red_since()
    {
        var id = ProjectRows.HandMadeId.Value;
        var redAt = new DateTimeOffset(2026, 11, 12, 8, 0, 0, TimeSpan.Zero);
        ProjectTruthPr[] prs =
        [
            new("https://github.com/acme/api/pull/1", "acme/api", 1, "PR 1", ProjectPrState.Conflict, DecidedAt: null, WaitingOn: null, WaitsOnYou: false) { Conflict = true, RedSince = redAt },
            new("https://github.com/acme/api/pull/2", "acme/api", 2, "PR 2", ProjectPrState.ChangesRequested, DecidedAt: null, WaitingOn: null, WaitsOnYou: false) { ChangesRequested = true },
        ];
        var card = new ProjectCard(id, ProjectOrigin.HandMade, "Kitchen", Description: null, ProjectState.Planned, StateSetByOwner: false, Health: null, Lead: null, Target: null, OpenIssues: null,
            Counting: false, OpenPrs: null, PrScope: null, LastActivity: null, FinishedAt: null, Repos: [], Links: [], Notes: null, Synced: true, Version: 1)
        {
            Truth = new ProjectTruth(prs, OpenItems: 0, DoneItems: 0, TotalItems: 0, RunningAgents: 0, Health: null, BlockedOnYou: false),
        };
        var api = new RoutedApi().On($"/sindri/projects/{id}", HttpStatusCode.OK, new GetProjectResponse(_fine, Viewer: null, [], card, Hidden: false, Updates: []));
        using var client = new ControlPlaneClient(_probe, SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: true, Prover: false), InMemoryHumanTokenStore.WithToken(), _ => ValueTask.FromResult((RepoName?)null)), handler: api);
        var verbs = new ProjectVerbs(client, new Output(_out, _error, SliceHarness.Json), (_, _) => Task.FromResult<Kernel.Error?>(null));

        var code = await verbs.Run(["project", "show", id], Token);

        var text = _out.ToString().ReplaceLineEndings("\n");
        Assert.Equal(0, code);
        Assert.Contains("  PR acme/api#1  conflict  2026-11-12T08:00:00Z  -  https://github.com/acme/api/pull/1\n", text, StringComparison.Ordinal);
        Assert.Contains("  PR acme/api#2  changesRequested  -  -  https://github.com/acme/api/pull/2\n", text, StringComparison.Ordinal);
    }
}
