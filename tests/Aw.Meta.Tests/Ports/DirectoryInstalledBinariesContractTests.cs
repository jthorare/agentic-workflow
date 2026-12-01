using System.Runtime.Versioning;
using Aw.Kernel.Testing;
using Aw.Meta.Core.Ports;
using Aw.Meta.Infrastructure.Build;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Ports;

[Lane(TestLane.Integration)]
public sealed class DirectoryInstalledBinariesContractTests : InstalledBinariesContract, IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aw-meta-inputs-").FullName;

    private string? _unreadable;

    protected override IInstalledBinaries Create(IReadOnlyList<(string Name, string Revision, string[]? Paths)>? binaries)
    {
        var inputs = Path.Combine(_root, "current", "inputs");
        if (binaries is null)
        {
            return new DirectoryInstalledBinaries(inputs);
        }

        _ = Directory.CreateDirectory(inputs);
        foreach (var (name, revision, paths) in binaries)
        {
            File.WriteAllText(Path.Combine(inputs, name + ".rev"), revision + "\n");
            File.WriteAllText(Path.Combine(inputs, name + ".sha256"), "0123\n");
            if (paths is not null)
            {
                File.WriteAllText(Path.Combine(inputs, name + ".paths"), string.Join('\n', paths) + "\n");
            }
        }

        return new DirectoryInstalledBinaries(inputs);
    }

    // A .rev with no read permission makes ReadAllLines throw UnauthorizedAccessException. Root ignores file permissions, so the case is
    // skipped there. Dispose gives the permission back so the temp tree can be deleted.
    [UnsupportedOSPlatform("windows")]
    protected override IInstalledBinaries CreateWithUnreadable((string Name, string Revision, string[] Paths) readable, string unreadable)
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "root ignores file permissions");
        _ = Create([(readable.Name, readable.Revision, readable.Paths), (unreadable, "bbb", ["src/Judge"])]);
        _unreadable = Path.Combine(_root, "current", "inputs", unreadable + ".rev");
        File.SetUnixFileMode(_unreadable, UnixFileMode.None);
        return new DirectoryInstalledBinaries(Path.Combine(_root, "current", "inputs"));
    }

    // install-cs.sh writes one pathspec per line with a trailing newline; a blank line is not a pathspec (an empty one would match the whole tree).
    [Fact]
    public async Task Blank_lines_in_a_paths_file_are_not_pathspecs()
    {
        var inputs = Path.Combine(_root, "blank", "inputs");
        _ = Directory.CreateDirectory(inputs);
        await File.WriteAllTextAsync(Path.Combine(inputs, "judge.rev"), "bbb\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(inputs, "judge.paths"), "src/Judge\n\n  \nsrc/Aw.Kernel\n", TestContext.Current.CancellationToken);

        var read = await new DirectoryInstalledBinaries(inputs).Read(CancellationToken.None);

        Assert.True(read.IsSuccess);
        Assert.Equal(["src/Judge", "src/Aw.Kernel"], read.Value[0].Paths);
    }

    // install-cs.sh's reuse() copies a .rev only when the earlier build has one, so a binary reused from a build older than .rev has a .sha256
    // and a .paths but no .rev. It must still be listed (with no revision, which health calls unknown), never left out.
    [Fact]
    public async Task A_binary_with_no_rev_file_is_listed_with_no_revision()
    {
        var inputs = Path.Combine(_root, "norev", "inputs");
        _ = Directory.CreateDirectory(inputs);
        await File.WriteAllTextAsync(Path.Combine(inputs, "judge.sha256"), "0123\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(inputs, "judge.paths"), "src/Judge\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(inputs, "sindri.rev"), "aaa\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(inputs, "sindri.sha256"), "4567\n", TestContext.Current.CancellationToken);

        var read = await new DirectoryInstalledBinaries(inputs).Read(CancellationToken.None);

        Assert.True(read.IsSuccess);
        Assert.Equal(["judge", "sindri"], read.Value.Select(static b => b.Name), StringComparer.Ordinal);
        Assert.Equal(string.Empty, read.Value[0].Revision);
        Assert.Equal(["src/Judge"], read.Value[0].Paths);
        Assert.Equal("aaa", read.Value[1].Revision);
    }

    public void Dispose()
    {
        if (_unreadable is not null && !OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_unreadable, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        Directory.Delete(_root, recursive: true);
    }
}
