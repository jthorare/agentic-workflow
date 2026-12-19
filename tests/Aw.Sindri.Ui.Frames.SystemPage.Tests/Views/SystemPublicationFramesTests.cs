using System.Net;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Frames.SystemPage.Tests.Views;

/// <summary>With both status endpoints available, the warning appears once and the indexed commit remains inspectable.</summary>
[Lane(TestLane.Integration)]
public sealed partial class SystemPublicationFramesTests : FrameHost
{
    private const string Lag = "orchard: code index is behind main; code-index-main-move rebuilds it on its next tick";
    private const string Code = "SND-CODEIDX-014";
    private const string ReplacedNotice = "Held map v15 was replaced by a newer build.";

    private static RouteAnswer PublishedMap(bool dated, bool replaced)
    {
        var publication = dated ? "\"2026-12-16T16:15:00Z\"" : "null";
        var prefix = replaced ? "\"" + ReplacedNotice + "\"," : string.Empty;
        return new RouteAnswer(HttpStatusCode.OK,
            $$"""{"state":"published","word":"published","reason":"TimedOut","stale":false,"staleRepos":[],"version":14,"publishedAt":{{publication}},"until":null,"lines":[{{prefix}}"Map v14 waited out its wait; the code index has caught up."]}""");
    }

    private void SeedRepoAndSessions(bool dated)
    {
        Server.MapPublishAnswer = PublishedMap(dated, replaced: false);
        // System exposes session names through the collector's diagnostic text, alongside the session counts.
        var source = new SessionProblemView("codex-records", "SND-SESSION-001", "Cannot read sessions orchard-build and orchard-review.");
        Server.Current = A.Status() with
        {
            Health = new HealthView("degraded", [new HealthProblemView(Code, Lag)]),
            Sessions = new SessionCountsView(2, 1, 1, Running: 1, ProblemRows: [source]),
        };
        Server.IndexStatusAnswer = SystemCardAndServiceScreenshotTests.CleanIndex(typical: true);
        Server.CodeIndexStatusAnswer = Index(stale: true);
    }

    [Fact]
    public Task Dated_snapshot_keeps_matching_and_unindexed_repos_on_screen_and_in_the_accessible_name() => OnUi(async () =>
    {
        const string Comparison = "Map v14 is current; the code index matches for aw-a (aw-a 1234567); not indexed yet: aw-b.";
        Server.MapPublishAnswer = new RouteAnswer(HttpStatusCode.OK,
            $$"""{"state":"published","word":"published","reason":"IndexReady","stale":false,"staleRepos":[],"version":14,"publishedAt":"2026-12-16T16:15:00Z","until":null,"lines":["{{Comparison}}"]}""");
        var (window, shell) = await Connected(s => s.Health.ContextMap.IsVisible, 1000, 1000);
        shell.GoTo(PageId.System);
        Settle(window);
        const string Expected = "Context map snapshot v14 · Published 2026-12-16 16:15 UTC " + Comparison;
        Assert.Contains(Expected, Words(Named<Border>(window, "ContextMapPanel")), StringComparison.Ordinal);
        Assert.Contains(Expected, shell.Health.ContextMap.Name, StringComparison.Ordinal);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Replaced_held_map_notice_precedes_the_snapshot_on_screen_and_in_the_accessible_name(bool dated) => OnUi(async () =>
    {
        Server.MapPublishAnswer = PublishedMap(dated, replaced: true);
        var (window, shell) = await Connected(s => s.Health.ContextMap.IsVisible, 1000, 1000);
        shell.GoTo(PageId.System);
        Settle(window);
        var history = Words(Named<Border>(window, "ContextMapPanel"));
        const string Expected = ReplacedNotice + " Context map snapshot v14";
        Assert.Contains(Expected, history, StringComparison.Ordinal);
        Assert.Contains(Expected, shell.Health.ContextMap.Name, StringComparison.Ordinal);
        Assert.DoesNotContain("has caught up", history, StringComparison.Ordinal);
    });

    [Theory]
    [InlineData(1000, true)]
    [InlineData(1280, true)]
    [InlineData(1280, false)]
    [InlineData(1728, true)]
    [InlineData(1000, false)]
    [InlineData(1728, false)]
    public Task Synthetic_repo_and_session_names_remain_readable_across_index_recovery(int width, bool dated) => OnUi(async () =>
    {
        SeedRepoAndSessions(dated);
        var (window, shell) = await Connected(s => s.Health.ContextMap.IsVisible, width, 1000);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        shell.GoTo(PageId.System);
        await Until(window, () => shell.Health.CodeIndex.HasGlyph, "Code index never loaded");
        var name = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"system-live-{width}-{(dated ? "dated" : "unknown")}");
        var overview = Named<StackPanel>(window, "OverviewPanel");
        Frame(window, name + "-behind", prefix: "");
        var words = Words(overview);
        Assert.Contains(Code, words, StringComparison.Ordinal);
        Assert.Contains(Lag, words, StringComparison.Ordinal);
        CheckSingleVisibleWarning(window, overview);
        CheckRepoDiagnostic(overview, Lag, "orchard @ abcdef0");
        Assert.DoesNotContain("has caught up", words, StringComparison.Ordinal);
        var history = Words(Named<Border>(overview, "ContextMapPanel"));
        Assert.Contains(dated ? "2026-12-16 16:15 UTC" : "Publication time unknown", history, StringComparison.Ordinal);

        Assert.Contains("Context map snapshot v14", history, StringComparison.Ordinal);
        CheckSyntheticSessions(window, overview, name);
        await ChangeLiveRepoAndRebuild(shell.Health, window, overview, name);
        Assert.Equal(history, Words(Named<Border>(overview, "ContextMapPanel")));

        await shell.Health.ContextMap.Refresh(A.Record().Url, Token);
        Assert.Contains("harbor: code index is 3 commits behind main", Words(overview), StringComparison.Ordinal);
        Server.Current = Server.Current with { Health = new HealthView("healthy", []) };
        Server.CodeIndexStatusAnswer = Index(stale: false, repo: "harbor");
        await shell.Health.Refresh(Token);
        await shell.Health.RefreshViews(A.Record().Url, Token);
        Frame(window, name + "-recovered", prefix: "");
        Assert.False(shell.Health.ToneWarn);
        Assert.Equal(history, Words(Named<Border>(overview, "ContextMapPanel")));
        Assert.DoesNotContain(Code, Words(overview), StringComparison.Ordinal);
        Assert.DoesNotContain("behind main", Words(overview), StringComparison.Ordinal);
        Assert.Contains("harbor @ 1234567", Words(overview), StringComparison.Ordinal);
    });

    private static void CheckSyntheticSessions(Window window, StackPanel overview, string name)
    {
        var agents = Named<Border>(overview, "AgentsCard");
        agents.BringIntoView();
        Frame(window, name + "-sessions", prefix: "");
        var sentence = Assert.Single(Named<ItemsControl>(agents, "AgentsProblems").GetVisualDescendants().OfType<TextBlock>());
        var inlines = sentence.Inlines;
        Assert.NotNull(inlines);
        var names = string.Concat(inlines.OfType<Run>().Select(run => run.Text));
        Assert.Contains("orchard-build", names, StringComparison.Ordinal);
        Assert.Contains("orchard-review", names, StringComparison.Ordinal);
        var scroll = overview.FindAncestorOfType<ScrollViewer>();
        Assert.NotNull(scroll);
        scroll.Offset = default;
    }

    // Keep the same map and warning code while both endpoints report a different repo, commit and rebuild.
    private async Task ChangeLiveRepoAndRebuild(HealthViewModel health, Window window, StackPanel overview, string name)
    {
        const string NewLag = "harbor: code index is 3 commits behind main; next rebuild at 16:45 UTC";
        Server.Current = Server.Current with { Health = new HealthView("degraded", [new HealthProblemView(Code, NewLag)]) };
        Server.CodeIndexStatusAnswer = Index(stale: true, repo: "harbor", lag: NewLag, previous: "456789abcdef0123456789abcdef0123456789ab");
        await health.Refresh(Token);
        await health.RefreshViews(A.Record().Url, Token);
        Frame(window, name + "-harbor-next-rebuild", prefix: "");
        CheckRepoDiagnostic(overview, NewLag, "harbor @ 456789a");
        Assert.DoesNotContain("next tick", Words(overview), StringComparison.Ordinal);
        Assert.DoesNotContain("orchard @", Words(overview), StringComparison.Ordinal);
        CheckSingleVisibleWarning(window, overview);
    }

    private static void CheckRepoDiagnostic(StackPanel overview, string message, string repoAndCommit)
    {
        var problems = Named<ItemsControl>(overview, "ProblemLines");
        var code = Assert.Single(problems.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && string.Equals(t.Text, Code, StringComparison.Ordinal));
        var row = Assert.IsType<Grid>(code.Parent);
        Assert.Contains(message, Words(row), StringComparison.Ordinal);
        Assert.Contains(repoAndCommit, Words(Named<ItemsControl>(overview, "CodeIndexLines")), StringComparison.Ordinal);
    }

    internal static string Words(Control root) =>
        string.Join(' ', root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));

    private static RouteAnswer Index(bool stale, string repo = "orchard", string lag = Lag, string previous = "abcdef0123456789abcdef0123456789abcdef01")
    {
        var commit = stale ? previous : "123456789abcdef0123456789abcdef012345678";
        var status = stale
            ? $$"""{"repo":"{{repo}}","state":"stale","embeddingsPercent":null,"waiting":null,"paused":false,"needsLook":true,"lookWords":"{{lag}}"}"""
            : $$"""{"repo":"{{repo}}","state":"ok","embeddingsPercent":null,"waiting":null,"paused":false,"needsLook":false,"lookWords":null}""";
        return new RouteAnswer(HttpStatusCode.OK,
            $$"""{"repos":[{"repo":"{{repo}}","state":"ok","commit":"{{commit}}","builtAt":"2026-12-16T16:00:00Z","layers":[{"layer":"structure","state":"ok","code":null,"detail":"ok"}],"counts":null}],"health":[{{status}}]}""");
    }
}
