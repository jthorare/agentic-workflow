using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Home;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>Moving's fold is remembered in the app's preferences, and starts folded when they say nothing (home spec §7.4; issue 7234).</summary>
[Lane(TestLane.Unit)]
public sealed class HomeMovingFoldTests
{
    private readonly InMemoryPreferencesStore _store = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static HomeRowView Moving => HomePages.Row("m") with { Group = "moving", WaitsOn = "CI" };

    private async Task<(ShellViewModel Shell, Preferences Preferences)> Started()
    {
        var preferences = new Preferences(_store);
        var shell = new ShellViewModel(new InMemoryEndpointRecords(), new FakeSindriApi(), new FakeTimeProvider(A.Noon), preferences, new FakeClipboard());
        await shell.Restore(Token);
        shell.HomeRows.Show([HomePages.Of(Moving)], HomePages.Now);
        return (shell, preferences);
    }

    [Theory]
    [InlineData("{\"version\":1}")]
    [InlineData("not json")]
    public void An_older_or_unreadable_file_leaves_Moving_folded(string file) =>
        Assert.False(PreferencesJson.Read(Encoding.UTF8.GetBytes(file)).HomeMovingExpanded);

    [Fact]
    public async Task An_unfolded_Moving_is_unfolded_after_a_restart_and_a_folded_one_folded()
    {
        var (first, written) = await Started();
        Assert.True(Assert.Single(first.HomeRows.Groups).IsCollapsed);
        first.HomeRows.Groups[0].IsCollapsed = false;
        await written.Flush();

        var (second, again) = await Started();
        Assert.False(Assert.Single(second.HomeRows.Groups).IsCollapsed);
        second.HomeRows.Groups[0].IsCollapsed = true;
        await again.Flush();

        Assert.True(Assert.Single((await Started()).Shell.HomeRows.Groups).IsCollapsed);
    }
}
