using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Sessions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The collector reads the table every 2 s, so on macOS too a process that did not change keeps what was read about it (#5742, the /proc table's #6418).</summary>
[Lane(TestLane.Unit)]
public sealed class MacProcessTableCacheTests
{
    private const string Started = "Wed Oct 21 15:12:45 2026";
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly Blocks _blocks = new();
    private readonly PsText _ps = new();
    private readonly MacProcessTable _table;

    public MacProcessTableCacheTests()
    {
        _table = new MacProcessTable(_ps, _blocks, ownUid: 501, _clock);
    }

    [Fact]
    public void An_unchanged_process_is_not_read_again_until_the_entry_is_old()
    {
        _blocks.Argv0 = "first";
        _ = Single();
        _blocks.Argv0 = "second";

        Assert.Equal(("first", 1), (Single().Argv0, _blocks.Reads));
        _clock.Advance(TimeSpan.FromSeconds(31));
        Assert.Equal("second", Single().Argv0);
    }

    [Fact]
    public void A_new_command_or_a_reused_pid_is_read_at_once()
    {
        _blocks.Argv0 = "first";
        _ = Single();
        _blocks.Argv0 = "second";
        _ps.Text = PsText.Row(Started, "/usr/local/bin/codex");
        Assert.Equal("second", Single().Argv0);
        _blocks.Argv0 = "third";
        _ps.Text = PsText.Row("Wed Oct 21 16:12:45 2026", "/usr/local/bin/codex");

        Assert.Equal("third", Single().Argv0);
    }

    [Fact]
    public void A_block_that_could_not_be_read_is_asked_for_on_the_next_pass()
    {
        Assert.Null(Single().Argv0);
        _blocks.Argv0 = "claude";

        Assert.Equal("claude", Single().Argv0);
    }

    private ProcessEntry Single() => Assert.Single(_table.Read(TestContext.Current.CancellationToken).Value);

    private sealed class Blocks : IMacProcessArguments
    {
        public string? Argv0 { get; set; }

        public int Reads { get; private set; }

        public MacArguments? Read(int pid)
        {
            Reads++;
            return Argv0 is null ? null : new MacArguments(Argv0, new Dictionary<string, string>(StringComparer.Ordinal));
        }
    }

    private sealed class PsText : Infrastructure.Processes.IMacTools
    {
        public string Text { get; set; } = Row(Started, "/usr/local/bin/claude");

        public static string Row(string started, string command) => $"  404     1   501 Ss   ??       {started}     {command}\n";

        public string? Run(string tool, IReadOnlyList<string> arguments, CancellationToken cancellationToken) => Text;
    }
}
