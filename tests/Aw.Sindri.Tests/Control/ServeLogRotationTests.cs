using System.Diagnostics;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Control;
using Aw.Sindri.Infrastructure.Locks;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Control;

/// <summary>serve.log within its limit (issue 7354).</summary>
public sealed class ServeLogRotationTests : IDisposable
{
    private static readonly string[] _old = [".1", ".2", ".3"];
    private readonly TempHome _home = new();

    private string Log => Path.Combine(_home.Path, "logs", "serve.log");

    public ServeLogRotationTests()
    {
        _ = Directory.CreateDirectory(Path.Combine(_home.Path, "logs"));
    }

    public void Dispose() => _home.Dispose();

    private ServeLogRotation Rotation(long limit, IReadOnlyList<int> standard) => new(new SindriSettings(_home.Path, string.Empty), limit, standard);

    /// <summary>The shell and the app append; launchd or a unit may not.</summary>
    [Theory(Timeout = 60_000), Trait("Lane", "integration")]
    [InlineData(">>")]
    [InlineData(">")]
    public async Task A_running_process_goes_on_in_a_new_file_and_no_line_is_lost(string redirect)
    {
        var code = await Child($"2{redirect}\"$1\"");

        Assert.Equal(0, code);
        Assert.Equal(["console before", "stream before"], await File.ReadAllLinesAsync(Log + ".1", TestContext.Current.CancellationToken));
        Assert.Equal(["console after", "stream after"], await File.ReadAllLinesAsync(Log, TestContext.Current.CancellationToken));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task A_log_that_the_process_does_not_write_is_left_alone()
    {
        await File.WriteAllTextAsync(Log, "of another serve\n", TestContext.Current.CancellationToken);

        var code = await Child("2>/dev/null <\"$1\"");   // a reader is no writer

        Assert.Equal(3, code);
        Assert.False(File.Exists(Log + ".1"));
    }

    [Fact, Trait("Lane", "integration")]
    public void Old_files_move_up_and_the_oldest_goes()
    {
        File.WriteAllText(Log + ".1", "one");
        File.WriteAllText(Log + ".2", "two");
        File.WriteAllText(Log + ".3", "three");
        File.WriteAllText(Log, "newest");
        using var output = Libc.OpenToAppend(Log);

        var rotated = Rotation(limit: 1, standard: [(int)output.DangerousGetHandle()]).Rotate();

        Assert.True(rotated);
        Assert.Equal(["newest", "one", "two"], _old.Select(n => File.ReadAllText(Log + n)), StringComparer.Ordinal);
        Assert.False(File.Exists(Log + ".4"));
        Assert.Equal(0, RandomAccess.GetLength(output));   // the descriptor leads to the new file
    }

    [Fact, Trait("Lane", "integration")]
    public void A_reader_stays_and_a_descriptor_closed_to_started_programs_stays_closed_to_them()
    {
        File.WriteAllText(Log, "old line");
        using var reader = File.OpenHandle(Log);
        using var output = Libc.OpenToAppend(Log);
        var descriptor = (int)output.DangerousGetHandle();

        Assert.True(Rotation(limit: 1, standard: [descriptor]).Rotate());

        Assert.Equal(8, RandomAccess.GetLength(reader));
        Assert.Equal(0, RandomAccess.GetLength(output));
        Assert.True(Libc.ClosesOnExec(descriptor));
    }

    [Fact, Trait("Lane", "integration")]
    public void When_the_new_file_cannot_be_made_no_old_file_moves()
    {
        File.WriteAllText(Log + ".1", "one");
        File.WriteAllText(Log, "newest");
        _ = Directory.CreateDirectory(Log + ".next");
        using var output = Libc.OpenToAppend(Log);
        var rotation = Rotation(limit: 1, standard: [(int)output.DangerousGetHandle()]);

        var failed = Record.Exception(() => rotation.Rotate());

        Assert.NotNull(failed);
        Assert.Equal(("newest", "one"), (File.ReadAllText(Log), File.ReadAllText(Log + ".1")));
        Assert.False(File.Exists(Log + ".2"));
    }

    [Fact, Trait("Lane", "integration")]
    public void The_log_of_the_launchd_job_is_rotated_too()
    {
        var daemon = Path.Combine(_home.Path, "logs", "serve-daemon.log");
        File.WriteAllText(Log, "of a serve before");
        File.WriteAllText(daemon, "of the job");
        using var output = Libc.OpenToAppend(daemon);

        Assert.True(Rotation(limit: 1, standard: [(int)output.DangerousGetHandle()]).Rotate());

        Assert.Equal("of the job", File.ReadAllText(daemon + ".1"));
        Assert.False(File.Exists(Log + ".1"));
    }

    [Fact, Trait("Lane", "integration")]
    public void A_log_under_its_limit_stays()
    {
        File.WriteAllText(Log, "short");
        using var output = Libc.OpenToAppend(Log);

        Assert.False(Rotation(limit: 100, standard: [(int)output.DangerousGetHandle()]).Rotate());
        Assert.False(File.Exists(Log + ".1"));
    }

    private async Task<int> Child(string redirects)
    {
        var self = Environment.ProcessPath!;
        var dll = string.Equals(Path.GetFileNameWithoutExtension(self), "dotnet", StringComparison.Ordinal) ? typeof(RotatingChild).Assembly.Location : string.Empty;
        var start = new ProcessStartInfo("/bin/sh") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var argument in new[] { "-c", $"exec \"$0\" ${{2:+\"$2\"}} {RotatingChild.Argument} \"$3\" {redirects}", self, Log, dll, _home.Path })
        {
            start.ArgumentList.Add(argument);
        }

        using var child = Process.Start(start)!;
        try
        {
            await child.WaitForExitAsync(TestContext.Current.CancellationToken);
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill();
            }
        }

        return child.ExitCode;
    }
}
