using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>An attended launch a card asked for starts its session like any other and opens no window: the card shows the terminal.</summary>
[Lane(TestLane.Integration)]
public sealed class LauncherNoViewerTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly FakeSessionHost _host = new();
    private readonly FakeTerminalViewer _viewer = new("warp", "Warp");

    public void Dispose() => _home.Dispose();

    [Theory]
    [InlineData(LaunchMode.Open)]
    [InlineData(LaunchMode.Resume)]
    public async Task A_launch_that_opens_nothing_calls_no_viewer_and_keeps_its_attach_command(LaunchMode mode)
    {
        var started = Assert.IsType<StartedLaunch>(await Start().Launch(Request(mode) with { NoViewer = true }, TestContext.Current.CancellationToken));

        Assert.Empty(_viewer.Requests);
        Assert.Equal((ViewerOutcomeKind.Skipped, "warp"), (started.Viewer.Kind, started.Viewer.ViewerKind));
        Assert.NotEmpty(started.Attach);
        _ = Assert.Single(_host.Started);
    }

    [Fact]
    public async Task A_host_the_card_cannot_show_still_opens_its_viewer()
    {
        _host.Kind = HostKind.T3;

        _ = Assert.IsType<StartedLaunch>(await Start().Launch(Request(LaunchMode.Open) with { NoViewer = true }, TestContext.Current.CancellationToken));

        _ = Assert.Single(_viewer.Requests);
    }

    [Fact]
    public async Task An_ordinary_attended_launch_still_opens_its_viewer()
    {
        _ = Assert.IsType<StartedLaunch>(await Start().Launch(Request(LaunchMode.Open), TestContext.Current.CancellationToken));

        _ = Assert.Single(_viewer.Requests);
    }

    private LaunchRequest Request(LaunchMode mode) => A.LaunchRequest().InDirectory(_home.Path).Build() with
    {
        Mode = mode,
        Resume = mode == LaunchMode.Resume ? SessionId.From("5e55e55e-0000-4000-8000-000000000001") : null,
    };

    private Launcher Start() => new(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => _host, _viewer, new LauncherOptions(_home.Path), new FakeTimeProvider(KnownInstants.Epoch))
    {
        ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
    });
}
