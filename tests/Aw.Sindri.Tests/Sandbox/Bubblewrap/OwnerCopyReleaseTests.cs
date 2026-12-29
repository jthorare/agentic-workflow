using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Infrastructure.Sandbox;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Tests.Sandbox.Bubblewrap;

/// <summary>What the cleanup of a sign-in copy does with folders it can't trust or can't write (#6231).</summary>
[Lane(TestLane.Unit)]
public sealed class OwnerCopyReleaseTests
{
    private static readonly LaunchId _first = LaunchId.From("LCH-" + new string('a', 32));
    private static readonly LaunchId _second = LaunchId.From("LCH-" + new string('b', 32));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_cleanup_checks_that_a_launch_folder_is_a_real_folder()
    {
        using var home = new FakeOwnerHome(LoginState.Ready);
        var source = home.Source();
        var elsewhere = home.Root + "/elsewhere";
        Directory.CreateDirectory(elsewhere + "/login");
        await File.WriteAllTextAsync(elsewhere + "/login/.credentials.json", "{}", Token);
        Directory.CreateDirectory(home.SindriHome + "/launches");
        _ = Directory.CreateSymbolicLink(home.SindriHome + "/launches/" + _first.Value, elsewhere);
        Directory.SetLastWriteTimeUtc(elsewhere + "/login", home.Clock.GetUtcNow().UtcDateTime);
        home.Clock.Advance(TimeSpan.FromMinutes(3));

        source.Release(new LoginHandle(home.SindriHome + "/launches/" + _first.Value + "/login"));
        var removed = source.SweepStale(static _ => false);

        Assert.Equal(0, removed);
        Assert.Empty(source.Copies());
        Assert.True(File.Exists(elsewhere + "/login/.credentials.json"));
    }

    [Fact]
    public async Task A_copy_with_no_mark_file_is_not_old_at_once()
    {
        using var home = new FakeOwnerHome(LoginState.Ready);
        var source = home.Source();
        var login = home.SindriHome + "/launches/" + _first.Value + "/login";
        Directory.CreateDirectory(login);
        await File.WriteAllTextAsync(login + "/.credentials.json", "{}", Token);
        Directory.SetLastWriteTimeUtc(login, home.Clock.GetUtcNow().UtcDateTime);

        var tooSoon = source.SweepStale(static _ => false);
        home.Clock.Advance(TimeSpan.FromMinutes(3));
        var later = source.SweepStale(static _ => false);

        Assert.Equal((0, 1), (tooSoon, later));
    }

    [Fact]
    public async Task A_file_that_cannot_be_deleted_is_named_and_stops_nothing_else()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "needs Unix file modes");
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var home = new FakeOwnerHome(LoginState.Ready);
        var log = new Lines();
        var source = new OwnerCopyCredentialSource(new OwnerCopyOptions(home.Root, home.SindriHome), home.Clock, log);
        var stuck = (await source.Prepare(AgentId.From("claude-code"), _first, Token)).Value.Handle;
        var other = (await source.Prepare(AgentId.From("claude-code"), _second, Token)).Value.Handle;
        home.Clock.Advance(TimeSpan.FromMinutes(3));
        var mode = File.GetUnixFileMode(stuck.Value);
        File.SetUnixFileMode(stuck.Value, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var removed = source.SweepStale(static _ => false);

            Assert.Equal(1, removed);
            Assert.False(File.Exists(other.Value + "/.credentials.json"));
            Assert.Contains(log.All, line => line.Contains(".credentials.json", StringComparison.Ordinal));
            Assert.DoesNotContain(log.All, line => line.Contains(home.Root, StringComparison.Ordinal));
        }
        finally
        {
            File.SetUnixFileMode(stuck.Value, mode);
        }
    }

    [Fact]
    public async Task A_folder_that_cannot_be_listed_does_not_end_the_release()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "needs Unix file modes");
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var home = new FakeOwnerHome(LoginState.Ready);
        var source = home.Source();
        var handle = (await source.Prepare(AgentId.From("claude-code"), _first, Token)).Value.Handle;
        var closed = handle.Value + "/backups";
        Directory.CreateDirectory(closed);
        var mode = File.GetUnixFileMode(closed);
        File.SetUnixFileMode(closed, UnixFileMode.None);
        try
        {
            source.Release(handle);

            Assert.False(File.Exists(handle.Value + "/.credentials.json"));
            Assert.Empty(source.Copies());
        }
        finally
        {
            File.SetUnixFileMode(closed, mode);
        }
    }

    [Fact]
    public async Task A_Sindri_home_written_with_a_trailing_slash_is_still_cleaned()
    {
        using var home = new FakeOwnerHome(LoginState.Ready);
        var source = new OwnerCopyCredentialSource(new OwnerCopyOptions(home.Root, home.SindriHome + "/"), home.Clock);
        var released = (await source.Prepare(AgentId.From("claude-code"), _first, Token)).Value.Handle;
        var swept = (await source.Prepare(AgentId.From("claude-code"), _second, Token)).Value.Handle;
        home.Clock.Advance(TimeSpan.FromMinutes(3));

        source.Release(released);
        var removed = source.SweepStale(static _ => false);

        Assert.False(File.Exists(released.Value + "/.credentials.json"));
        Assert.False(File.Exists(swept.Value + "/.credentials.json"));
        Assert.Equal(1, removed);
    }

    [Fact]
    public async Task A_delete_goes_to_the_opened_folder()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "needs openat");
        using var home = new FakeOwnerHome(LoginState.Ready);
        var source = home.Source();
        var login = (await source.Prepare(AgentId.From("claude-code"), _first, Token)).Value.Handle.Value;
        var outside = home.Root + "/outside";
        Directory.CreateDirectory(outside);
        await File.WriteAllTextAsync(outside + "/.credentials.json", "{}", Token);
        var swapped = false;
        source.BeforeDelete = file =>
        {
            if (!swapped)
            {
                swapped = true;
                Directory.Move(login, login + ".moved");
                _ = Directory.CreateSymbolicLink(login, outside);
            }
        };

        source.Release(new LoginHandle(login));

        Assert.True(swapped);
        Assert.True(File.Exists(outside + "/.credentials.json"));
        Assert.False(File.Exists(login + ".moved/.credentials.json"));
    }

    [Fact]
    public async Task The_listing_of_a_copy_folder_follows_no_link()
    {
        using var home = new FakeOwnerHome(LoginState.Ready);
        var source = home.Source();
        var login = (await source.Prepare(AgentId.From("claude-code"), _first, Token)).Value.Handle.Value;
        var outside = home.Root + "/outside";
        Directory.CreateDirectory(outside);
        await File.WriteAllTextAsync(outside + "/notes.txt", "x", Token);
        _ = Directory.CreateSymbolicLink(login + "/linked", outside);

        source.Release(new LoginHandle(login));

        Assert.False(Directory.Exists(login));
        Assert.True(File.Exists(outside + "/notes.txt"));
    }

    [Fact]
    public void A_copy_that_is_left_in_place_is_logged()
    {
        using var home = new FakeOwnerHome(LoginState.Ready);
        var log = new Lines();
        var source = new OwnerCopyCredentialSource(new OwnerCopyOptions(home.Root, home.SindriHome), home.Clock, log);

        source.Release(new LoginHandle(home.Root + "/elsewhere/" + _first.Value + "/login"));

        Assert.Contains(log.All, line => line.Contains("left in place", StringComparison.Ordinal));
    }

    private sealed class Lines : ILogger<OwnerCopyCredentialSource>
    {
        private readonly List<string> _all = [];

        public IReadOnlyList<string> All => _all;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _all.Add(formatter(state, exception) + exception?.Message);
    }
}
