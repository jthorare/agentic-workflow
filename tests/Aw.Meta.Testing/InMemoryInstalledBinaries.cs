using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Testing;

/// <summary>The in-memory IInstalledBinaries: the one fake, kept honest by InstalledBinariesContract.</summary>
public sealed class InMemoryInstalledBinaries : IInstalledBinaries
{
    private readonly List<InstalledBinary> _binaries = [];

    /// <summary>When true, <see cref="Read"/> fails as an unreadable inputs directory does.</summary>
    public bool Unreadable { get; set; }

    /// <summary>Records a binary of the installed build.</summary>
    /// <param name="name">The binary's name.</param>
    /// <param name="revision">The commit it was published from.</param>
    /// <param name="paths">Its input pathspecs, or null for an install that recorded none.</param>
    /// <returns>This fake.</returns>
    public InMemoryInstalledBinaries With(string name, string revision, params string[]? paths)
    {
        _binaries.Add(new InstalledBinary(name, revision, paths));
        return this;
    }

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<InstalledBinary>>> Read(CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<IReadOnlyList<InstalledBinary>>>(Unreadable
            ? MetaErrors.HostUnreadable.With("the installed build's inputs can't be read")
            : _binaries.OrderBy(static b => b.Name, StringComparer.Ordinal).ToArray());
}
