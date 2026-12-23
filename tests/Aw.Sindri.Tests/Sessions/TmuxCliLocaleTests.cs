using System.Runtime.Versioning;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Sessions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>
/// #5679: a tmux client with no UTF-8 locale prints the tabs of a format as '_', so no row parses. Sindri's calls go through a script that drops the whole
/// environment, as a launchd job has none, to a private server (tmux -L aw-co2b-&lt;pid&gt;-locale, never the default one or a team's).
/// </summary>
[UnsupportedOSPlatform("windows")]
public sealed class TmuxCliLocaleTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("aw-tmux-locale").FullName;
    private PrivateTmux? _server;

    [Fact, Trait("Lane", "integration")]
    public void TmuxCli_reads_the_panes_without_a_locale()
    {
        _server = PrivateTmux.Start("locale");
        Assert.SkipWhen(_server is null, "tmux isn't installed or its private server didn't start");
        var bare = Path.Combine(_directory, "tmux");
        _ = ExecutableScript.Write(bare, "exec env -i PATH=\"$PATH\" tmux \"$@\"\n");
        var cli = new TmuxCli(new FakeTimeProvider(new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero)), bare, TimeSpan.FromSeconds(5));

        var view = cli.Read(_server.Socket, TestContext.Current.CancellationToken);

        Assert.True(view.IsSuccess);
        var pane = Assert.Single(view.Value.Panes);
        Assert.Equal(("co2b", _server.Pane), (pane.Session, pane.Pane));
    }

    public void Dispose()
    {
        _server?.Dispose();
        Directory.Delete(_directory, recursive: true);
    }
}
