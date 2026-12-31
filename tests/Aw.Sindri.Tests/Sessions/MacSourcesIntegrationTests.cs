using System.Diagnostics;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Sessions;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The macOS sources against the real ps, lsof and argument block of this machine; skipped everywhere else.</summary>
[Lane(TestLane.Integration)]
public sealed class MacSourcesIntegrationTests
{
    private static MacProcessTable Table()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "the macOS sources run on macOS");
        return MacSessionSources.Table(TimeProvider.System);
    }

    [Fact]
    public void The_table_finds_this_test_process_with_its_start_cwd_and_files()
    {
        var table = Table();
        var self = Environment.ProcessId;

        var entry = table.Read(TestContext.Current.CancellationToken).Value.Single(p => p.Pid == self);
        var started = new DateTimeOffset(Process.GetCurrentProcess().StartTime).ToUnixTimeSeconds();

        Assert.InRange(entry.StartTicks, started - 2, started + 2);
        Assert.NotNull(entry.Argv0);
        Assert.Equal(Path.GetFullPath(Environment.CurrentDirectory), Path.GetFullPath(table.Cwd(self) ?? string.Empty));
        Assert.NotEmpty(table.OpenFiles(self));
    }

    [Fact]
    public async Task The_working_folder_of_a_real_process_is_read_back_whatever_its_name_holds()
    {
        var table = Table();
        var root = Directory.CreateTempSubdirectory("aw-cwd");
        try
        {
            // one letter as one character and as two, other scripts, a real backslash before an x41, a newline
            var folder = Directory.CreateDirectory(Path.Combine(root.FullName, "\u00e9 e\u0301 \u00fc \u65e5\u672c a\\x41\nb")).FullName;
            var info = new ProcessStartInfo("/bin/sleep") { UseShellExecute = false, WorkingDirectory = folder };
            info.ArgumentList.Add("120");
            using var child = Process.Start(info) ?? throw new InvalidOperationException("sleep did not start");
            try
            {
                // lsof gives the real path, and the temp folder is reached through the /var link
                Assert.Equal(RealPath.Of(folder), table.Cwd(child.Id), StringComparer.Ordinal);
            }
            finally
            {
                child.Kill();
                await child.WaitForExitAsync(TestContext.Current.CancellationToken);
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void A_child_with_a_planted_secret_shows_only_its_allowlisted_names()
    {
        var table = Table();
        var info = new ProcessStartInfo("sleep") { UseShellExecute = false };
        info.ArgumentList.Add("120");
        info.Environment["TERM_PROGRAM"] = "WarpTerminal";
        info.Environment["ANTHROPIC_API_KEY"] = ProcessTableContract.PlantedToken;
        using var child = Process.Start(info) ?? throw new InvalidOperationException("sleep did not start");
        try
        {
            var environment = table.Environment(child.Id);

            Assert.SkipWhen(environment.Count == 0, "macOS hides the environment of an Apple binary (sleep) while System Integrity Protection is on");
            Assert.Equal("WarpTerminal", environment["TERM_PROGRAM"]);
            Assert.DoesNotContain(environment.Values, static v => v.Contains(ProcessTableContract.PlantedToken, StringComparison.Ordinal));
            Assert.All(environment.Keys, static k => Assert.Contains(k, EnvironmentAllowlist.Names));
        }
        finally
        {
            child.Kill();
            child.WaitForExit();
        }
    }

    [Fact]
    public void A_socket_this_process_listens_on_is_found_through_its_descriptor_and_the_socket_table()
    {
        var table = Table();
        var path = Path.Combine(Path.GetTempPath(), "aw-mac-" + RealTime.NewGuid().ToString("N")[..8] + ".sock");
        using var socket = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified);
        socket.Bind(new System.Net.Sockets.UnixDomainSocketEndPoint(path));
        socket.Listen(1);
        try
        {
            var sockets = MacSessionSources.Sockets().Read();
            var keys = table.OpenFiles(Environment.ProcessId).Select(static f => f.StartsWith("socket:[", StringComparison.Ordinal) && long.TryParse(f.AsSpan(8, f.Length - 9), out var key) ? (long?)key : null).OfType<long>();

            // Two asserts, so a failure names the read that broke.
            var listening = Assert.Single(sockets, s => s.Value.EndsWith(Path.GetFileName(path), StringComparison.Ordinal)).Key;
            Assert.Contains(listening, keys);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void HostRules_and_macOS_sources_detect_a_real_tmux_server_socket_session_and_pane()
    {
        var table = Table();
        using var server = PrivateTmux.Start("mac-host");
        Assert.SkipWhen(server is null, "tmux isn't installed or its private server didn't start");
        var (paneId, panePid) = Assert.NotNull(server.NewPane("sleep 120"));

        var entries = table.Read(TestContext.Current.CancellationToken).Value.ToDictionary(static p => p.Pid);
        var paneProcess = entries[panePid];
        var pass = new SourcePass([], [], TimeSpan.FromSeconds(30), [], new FakeTimeProvider(KnownInstants.Epoch), TestContext.Current.CancellationToken);
        var tmux = new TmuxCli(new FakeTimeProvider(KnownInstants.Epoch), "tmux", TimeSpan.FromSeconds(5));
        var sources = new PassHostSources(pass, table, MacSessionSources.Sockets(), tmux, new FakeTeamNames(), new FakeTerminalNames());

        var host = HostRules.Detect(new HostQuery(entries, paneProcess, new Dictionary<string, string>(StringComparer.Ordinal)), sources);

        Assert.Equal("tmux", host.Kind);
        Assert.NotNull(host.Tmux);
        Assert.NotNull(host.Tmux.Socket);
        Assert.True(Path.IsPathRooted(host.Tmux.Socket));
        Assert.Equal(Path.GetFileName(server.Socket), Path.GetFileName(host.Tmux.Socket));
        Assert.Equal("co2b", host.Tmux.Session);
        Assert.Equal(paneId, host.Tmux.Pane);
    }
}
