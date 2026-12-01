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

    /// <summary>The adapter holding <paramref name="readable"/> as an install records it and <paramref name="unreadable"/> whose .rev can't be read.</summary>
    /// <param name="readable">Name, revision and pathspecs of the binary that reads.</param>
    /// <param name="unreadable">The name of the binary whose record can't be read.</param>
    /// <returns>The adapter.</returns>
    protected abstract IInstalledBinaries CreateWithUnreadable((string Name, string Revision, string[] Paths) readable, string unreadable);

    /// <summary>One binary whose record can't be read is still listed, marked unreadable, and the others read normally.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task One_unreadable_record_marks_only_that_binary()
    {
        var read = await CreateWithUnreadable(("sindri", "aaa", ["src/Sindri"]), "judge").Read(CancellationToken.None);

        Expect.That(read.IsSuccess, "the read succeeds");
        Expect.That(read.Value.Select(static b => b.Name).SequenceEqual(["judge", "sindri"], StringComparer.Ordinal), "both listed, ordered by name");
        Expect.That(read.Value[0] is { Unreadable: true, Paths: null } && read.Value[0].Revision.Length == 0, "judge is unreadable, with no revision and no paths");
        Expect.That(!read.Value[1].Unreadable && string.Equals(read.Value[1].Revision, "aaa", StringComparison.Ordinal) && read.Value[1].Paths!.SequenceEqual(["src/Sindri"], StringComparer.Ordinal), "sindri reads normally"); // why: sindri has a .paths file
    }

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
