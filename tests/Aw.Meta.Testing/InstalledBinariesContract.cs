using Aw.Meta.Core.Ports;
using Xunit;

namespace Aw.Meta.Testing;

/// <summary>The IInstalledBinaries contract: the same tests run against the in-memory fake and the inputs-directory reader.</summary>
public abstract class InstalledBinariesContract
{
    /// <summary>The adapter under test, holding <paramref name="binaries"/> as an install would record them.</summary>
    /// <param name="binaries">Name, revision and pathspecs (null: no .paths file) per binary; null for no installed build at all.</param>
    /// <returns>The adapter.</returns>
    protected abstract IInstalledBinaries Create(IReadOnlyList<(string Name, string Revision, string[]? Paths)>? binaries);

    /// <summary>Each binary reads back with its revision and pathspecs, ordered by name.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Each_binary_reads_with_its_revision_and_paths_ordered_by_name()
    {
        var read = await Create([("sindri", "aaa", ["src/Sindri", "Directory.*"]), ("judge", "bbb", ["src/Judge"])]).Read(CancellationToken.None);

        Expect.That(read.IsSuccess, "the record reads");
        Expect.That(read.Value.Select(static b => b.Name).SequenceEqual(["judge", "sindri"], StringComparer.Ordinal), "ordered by name");
        Expect.That(read.Value[1].Revision == "aaa" && read.Value[1].Paths!.SequenceEqual(["src/Sindri", "Directory.*"], StringComparer.Ordinal), "the revision and pathspecs, in order");
    }

    /// <summary>A binary whose install recorded no pathspecs reads with null paths, so the caller can say unknown.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_binary_without_paths_reads_null_paths()
    {
        var read = await Create([("judge", "bbb", null)]).Read(CancellationToken.None);

        Expect.That(read.IsSuccess && read.Value.Count == 1 && read.Value[0].Paths is null, "paths are null, not empty");
    }

    /// <summary>A box with no installed build reads as no binaries.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task No_installed_build_reads_empty()
    {
        var read = await Create(binaries: null).Read(CancellationToken.None);

        Expect.That(read.IsSuccess && read.Value.Count == 0, "no binaries");
    }
}
