using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Tests.Agents;

/// <summary>The key-to-paint probe of the app's terminals.</summary>
[Lane(TestLane.Unit)]
public sealed class TerminalLatencyTests
{
    [Fact]
    public void The_render_of_the_frame_after_a_key_writes_one_sample()
    {
        List<string> lines = [];
        var probe = new TerminalLatency(TimeProvider.System, lines.Add);
        var grid = TerminalFrameParser.Parse("a", string.Empty);

        probe.Painted(grid, static () => "here");
        probe.Framed(grid, probe.Stamp() ?? 0);
        probe.Painted(grid, static () => "here");
        probe.Painted(grid, static () => "here");

        Assert.StartsWith("1 here ", Assert.Single(lines), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_failed_write_disables_the_probe(bool denied)
    {
        var attempts = 0;
        var probe = new TerminalLatency(TimeProvider.System, _ =>
        {
            attempts++;
            throw denied ? new UnauthorizedAccessException() : new DirectoryNotFoundException();
        });
        var grid = TerminalFrameParser.Parse("a", string.Empty);

        probe.Framed(grid, probe.Stamp() ?? 0);
        probe.Painted(grid, static () => "here");
        probe.Framed(grid, 0);
        probe.Painted(grid, static () => "here");

        Assert.Null(probe.Stamp());
        Assert.Equal(1, attempts);
    }

    [Fact]
    public void A_probe_with_no_file_takes_no_stamp() => Assert.Null(new TerminalLatency(TimeProvider.System, write: null).Stamp());
}
