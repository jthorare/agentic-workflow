using Aw.Kernel.Testing;
using Aw.Meta.Core.Ports;
using Aw.Meta.Infrastructure.Build;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Ports;

[Lane(TestLane.Integration)]
public sealed class DirectoryInstalledBinariesContractTests : InstalledBinariesContract, IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aw-meta-inputs-").FullName;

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

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
