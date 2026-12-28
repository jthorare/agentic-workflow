using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Sessions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The collector reads the table every 2 s, so a process that did not change keeps what was read about it (#6418).</summary>
public sealed class ProcProcessTableCacheTests : IDisposable
{
    private const int Uid = 1000;
    private readonly string _root = Directory.CreateTempSubdirectory("aw-proc").FullName;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly ProcProcessTable _table;

    public ProcProcessTableCacheTests()
    {
        _table = new ProcProcessTable(_root, Uid, _clock);
        _ = Directory.CreateDirectory(Path.Combine(_root, "100"));
        Comm("claude");
        Status(Uid);
        CommandLine("first");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact, Trait("Lane", "integration")]
    public void An_unchanged_process_is_not_read_again_until_the_entry_is_old()
    {
        _ = Single();
        CommandLine("second");

        Assert.Equal("first", Single().Argv0);
        _clock.Advance(TimeSpan.FromSeconds(31));
        Assert.Equal("second", Single().Argv0);
    }

    [Fact, Trait("Lane", "integration")]
    public void A_new_command_name_or_a_reused_pid_is_read_at_once()
    {
        _ = Single();
        CommandLine("second");
        Comm("codex");

        Assert.Equal("second", Single().Argv0);
        CommandLine("third");
        Comm("codex", startTicks: 6000);
        Assert.Equal("third", Single().Argv0);
    }

    [Fact, Trait("Lane", "integration")]
    public void Another_users_process_stays_out_without_reading_its_status_again()
    {
        Status(Uid + 1);
        Assert.False(_table.Read(TestContext.Current.CancellationToken).IsSuccess);
        Status(Uid);

        Assert.False(_table.Read(TestContext.Current.CancellationToken).IsSuccess);
        _clock.Advance(TimeSpan.FromSeconds(31));
        Assert.Equal(100, Single().Pid);
    }

    private ProcessEntry Single() => Assert.Single(_table.Read(TestContext.Current.CancellationToken).Value);

    private void Comm(string comm, long startTicks = 5000) =>
        File.WriteAllText(Path.Combine(_root, "100", "stat"), string.Create(CultureInfo.InvariantCulture, $"100 ({comm}) S 1 100 100 34816 -1 4194560 0 0 0 0 0 0 0 0 20 0 1 0 {startTicks} 0\n"));

    private void Status(int uid) =>
        File.WriteAllText(Path.Combine(_root, "100", "status"), string.Create(CultureInfo.InvariantCulture, $"Name:\tx\nUid:\t{uid}\t{uid}\t{uid}\t{uid}\n"));

    private void CommandLine(string argv0) => File.WriteAllText(Path.Combine(_root, "100", "cmdline"), argv0 + "\0rest\0");
}
