using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Json;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.Views.Icons;
using static Aw.Sindri.Ui.Frames.SystemPage.Tests.Views.SystemPageFrames;

namespace Aw.Sindri.Ui.Frames.SystemPage.Tests.Views;

public sealed partial class SystemPublicationFramesTests
{
    [Theory]
    [InlineData(1000)]
    [InlineData(1280)]
    [InlineData(1728)]
    public Task Api_golden_maps_the_rebuild_to_demo_until_that_index_catches_up(int width) => OnUi(async () =>
    {
        SeedRepoAndSessions(dated: true);
        var status = RouteAnswer.Api("status", "code-index-stale");
        var served = AwJson.Deserialize<StatusView>(Encoding.UTF8.GetBytes(status.Body), SindriApiClient.Json).Value;
        // Manual refresh accepts only the process epoch checked by the shell's ping. The golden and fake have different epochs.
        Server.Current = served with { Epoch = Server.Pong.Epoch };
        Server.CodeIndexStatusAnswer = RouteAnswer.Api("code-index-status", "stale-repo");
        var (window, shell) = await Connected(s => s.Health.ContextMap.IsVisible, width, 1000);
        shell.GoTo(PageId.System);
        await Until(window, () => shell.Health.CodeIndex.HasGlyph);
        var overview = Named<StackPanel>(window, "OverviewPanel");
        var map = Named<Border>(overview, "ContextMapPanel");
        var history = Words(map);
        Assert.Contains("Context map snapshot v14 · Published 2026-12-16 16:15 UTC", history, StringComparison.Ordinal);
        var name = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"system-api-golden-{width}");
        Frame(window, name + "-behind", prefix: "");
        CheckDemoRow(overview);
        CheckSingleVisibleWarning(window, overview);

        await shell.Health.ContextMap.Refresh(A.Record().Url, Token);
        Settle(window);
        CheckDemoRow(overview);
        Assert.Equal(history, Words(map));

        Server.Current = Server.Current with { Health = new HealthView("healthy", []) };
        Server.CodeIndexStatusAnswer = RouteAnswer.Api("code-index-status", "all-repos");
        await shell.Health.Refresh(Token);
        await shell.Health.RefreshViews(A.Record().Url, Token);
        Frame(window, name + "-caught-up", prefix: "");
        Assert.False(shell.Health.ToneWarn);
        Assert.DoesNotContain(Code, Words(overview), StringComparison.Ordinal);
        Assert.DoesNotContain("next tick", Words(overview), StringComparison.Ordinal);
        Assert.Contains("demo @ 0123456", Words(Named<ItemsControl>(overview, "CodeIndexLines")), StringComparison.Ordinal);
        Assert.Equal(history, Words(map));
    });

    private static void CheckSingleVisibleWarning(Window window, StackPanel overview)
    {
        Assert.False(Named<Border>(overview, "Headline").IsEffectivelyVisible);
        Assert.False(Named<TextBlock>(overview, "HealthSentence").IsEffectivelyVisible);
        var message = Assert.Single(overview.GetVisualDescendants().OfType<TextBlock>(),
            t => t.IsEffectivelyVisible && t.Text?.Contains("behind main", StringComparison.Ordinal) == true);
        var row = Assert.IsType<Grid>(message.Parent);
        var glyph = Assert.Single(overview.GetVisualDescendants().OfType<StateIcon>(), icon => icon.IsEffectivelyVisible && icon.Glyph == StateGlyph.Warning);
        Assert.Same(row, glyph.Parent);
        var origin = Assert.NotNull(row.TranslatePoint(default, window));
        Assert.InRange(origin.Y, 48, window.ClientSize.Height - row.Bounds.Height);
        Assert.InRange(origin.X, 0, window.ClientSize.Width - row.Bounds.Width);
        CheckScreenshot(window, pixels => pixels.CheckAmberWarning(glyph));
    }

    private static void CheckDemoRow(StackPanel overview)
    {
        var diagnostics = Named<ItemsControl>(overview, "ProblemLines");
        var row = Assert.Single(diagnostics.GetVisualDescendants().OfType<Grid>(), g => g.Classes.Contains("row") && g.IsEffectivelyVisible);
        var message = Assert.IsType<TextBlock>(row.Children[1]);
        var code = Assert.IsType<TextBlock>(row.Children[2]);
        Assert.True(message.IsEffectivelyVisible && code.IsEffectivelyVisible);
        Assert.Equal("SND-CODEIDX-014", code.Text);
        Assert.StartsWith("demo: code index is behind main", message.Text, StringComparison.Ordinal);
        Assert.EndsWith("code-index-main-move rebuilds it on its next tick", message.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("other", message.Text, StringComparison.Ordinal);
        var builds = Words(Named<ItemsControl>(overview, "CodeIndexLines"));
        Assert.Contains("demo @ 0123456", builds, StringComparison.Ordinal);
        Assert.Contains("other @ 0123456", builds, StringComparison.Ordinal);
        Assert.DoesNotContain("behind main", builds, StringComparison.Ordinal);
    }
}
