using System.Net;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Frames.Panels.Tests.Views;

/// <summary>With both status endpoints available, the warning appears once and the indexed commit remains inspectable.</summary>
[Lane(TestLane.Integration)]
public sealed class SystemPublicationFramesTests : FrameHost
{
    private const string Lag = "orchard: code index is behind main; code-index-main-move rebuilds it on its next tick";
    private const string Code = "SND-CODEIDX-014";

    [Theory]
    [InlineData(1000, true)]
    [InlineData(1728, true)]
    [InlineData(1000, false)]
    [InlineData(1728, false)]
    public Task A_live_repo_keeps_its_build_details_separate_from_the_map(int width, bool dated) => OnUi(async () =>
    {
        var publication = dated ? "\"2026-12-16T16:15:00Z\"" : "null";
        Server.MapPublishAnswer = new RouteAnswer(HttpStatusCode.OK,
            $$"""{"state":"published","word":"published","reason":"TimedOut","stale":false,"staleRepos":[],"version":14,"publishedAt":{{publication}},"until":null,"lines":["Map v14 waited out its wait; the code index has caught up."]}""");
        Server.Current = A.Status() with { Health = new HealthView("degraded", [new HealthProblemView(Code, Lag)]) };
        Server.CodeIndexStatusAnswer = Index(stale: true);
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
        Assert.Equal(2, words.Split("behind main", StringSplitOptions.None).Length);
        Assert.Contains("orchard @ abcdef0", words, StringComparison.Ordinal);
        Assert.DoesNotContain("has caught up", words, StringComparison.Ordinal);
        var history = Words(Named<Border>(overview, "ContextMapPanel"));
        Assert.Contains(dated ? "2026-12-16 16:15 UTC" : "Publication time unknown", history, StringComparison.Ordinal);

        Server.Current = A.Status() with { Health = new HealthView("healthy", []) };
        Server.CodeIndexStatusAnswer = Index(stale: false);
        await shell.Health.Refresh(Token);
        await shell.Health.RefreshViews(A.Record().Url, Token);
        Frame(window, name + "-recovered", prefix: "");
        Assert.Equal(history, Words(Named<Border>(overview, "ContextMapPanel")));
        Assert.DoesNotContain(Code, Words(overview), StringComparison.Ordinal);
        Assert.DoesNotContain("behind main", Words(overview), StringComparison.Ordinal);
        Assert.Contains("orchard @ 1234567", Words(overview), StringComparison.Ordinal);
    });

    [Theory]
    [InlineData(1000)]
    [InlineData(1280)]
    public Task Only_the_service_with_a_recorded_run_has_a_tick(int width) => OnUi(async () =>
    {
        Server.ServiceView = RouteAnswer.Api("services", "ran-ok");
        var (window, shell) = await Connected(width: width);
        shell.GoTo(PageId.System);
        Settle(window);
        var list = Named<ItemsControl>(window, "ServicesList");
        var tick = Assert.Single(list.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("run-tick") && b.IsEffectivelyVisible));
        Assert.Contains("heartbeat", Words(Assert.IsType<Panel>(tick.Parent)), StringComparison.Ordinal);
        tick.BringIntoView();
        Frame(window, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"system-service-run-{width}"), prefix: "");
    });

    private static string Words(Control root) =>
        string.Join(' ', root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));

    private static RouteAnswer Index(bool stale)
    {
        var commit = stale ? "abcdef0123456789abcdef0123456789abcdef01" : "123456789abcdef0123456789abcdef012345678";
        var status = stale
            ? $$"""{"repo":"orchard","state":"stale","embeddingsPercent":null,"waiting":null,"paused":false,"needsLook":true,"lookWords":"{{Lag}}"}"""
            : """{"repo":"orchard","state":"ok","embeddingsPercent":null,"waiting":null,"paused":false,"needsLook":false,"lookWords":null}""";
        return new RouteAnswer(HttpStatusCode.OK,
            $$"""{"repos":[{"repo":"orchard","state":"ok","commit":"{{commit}}","builtAt":"2026-12-16T16:00:00Z","layers":[{"layer":"structure","state":"ok","code":null,"detail":"ok"}],"counts":null}],"health":[{{status}}]}""");
    }
}
