using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;

namespace Aw.Sindri.Ui.Tests.Desktop;

[Lane(TestLane.Integration)]
public sealed class FreezeLogTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sindri-ui-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void The_log_keeps_the_newest_200_lines_for_the_user_only()
    {
        var path = Path.Combine(_dir, "ui", "freezes.log");
        var log = new FreezeLog(path);

        for (var i = 0; i < 205; i++)
        {
            log.Write(i.ToString(CultureInfo.InvariantCulture));
        }

        var lines = File.ReadAllLines(path);
        Assert.Equal(200, lines.Length);
        Assert.Equal("5", lines[0]);
        Assert.Equal("204", lines[^1]);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        }
    }

    [Fact]
    public void Lines_written_at_the_same_moment_are_all_kept_whole()
    {
        var path = Path.Combine(_dir, "ui", "freezes.log");
        var log = new FreezeLog(path);
        string[] written = [.. Enumerable.Range(0, 100).Select(static i => new string('x', 500) + i.ToString(CultureInfo.InvariantCulture))];

        _ = Parallel.ForEach(written, new ParallelOptions { MaxDegreeOfParallelism = 8 }, log.Write);

        Assert.Equal(written.Order(StringComparer.Ordinal), File.ReadAllLines(path).Order(StringComparer.Ordinal));
    }
}
