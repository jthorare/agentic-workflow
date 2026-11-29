using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Infrastructure.Build;

/// <summary>
/// IInstalledBinaries over $AW_STATE_DIR/bin/cs/current/inputs: a binary is any stem of a &lt;name&gt;.sha256, &lt;name&gt;.rev or &lt;name&gt;.paths
/// file. Its &lt;name&gt;.rev's first line is the commit, or "" when there is no .rev (install-cs.sh reuses a binary from a build older than
/// .rev without one, and that binary must read as unknown, never be left out). Its &lt;name&gt;.paths, when the install wrote one, holds one git
/// pathspec per line; blank lines are not pathspecs, since an empty one matches the whole tree. A .rev or .paths that exists but can't be
/// read marks only that binary unreadable; a directory that can't be listed fails the whole read.
/// </summary>
/// <param name="inputs">The build's inputs directory.</param>
internal sealed class DirectoryInstalledBinaries(string inputs) : IInstalledBinaries
{
    private static readonly string[] _recordPatterns = ["*.sha256", "*.rev", "*.paths"];

    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<InstalledBinary>>> Read(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(inputs))
        {
            return Array.Empty<InstalledBinary>();
        }

        try
        {
            var found = new List<InstalledBinary>();
            var names = _recordPatterns
                .SelectMany(pattern => Directory.EnumerateFiles(inputs, pattern))
                .Select(Path.GetFileNameWithoutExtension)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal);
            foreach (var name in names)
            {
                found.Add(await Binary(name, cancellationToken).ConfigureAwait(false));
            }

            return found.OrderBy(static b => b.Name, StringComparer.Ordinal).ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return MetaErrors.HostUnreadable.With($"the installed build's inputs at {inputs} can't be read: {e.Message}");
        }
    }

    // One binary's record. A .rev or .paths that can't be read marks this binary unreadable, so the other binaries are still judged.
    private async ValueTask<InstalledBinary> Binary(string name, CancellationToken cancellationToken)
    {
        try
        {
            var rev = Path.Combine(inputs, name + ".rev");
            var revision = File.Exists(rev)
                ? (await File.ReadAllLinesAsync(rev, cancellationToken).ConfigureAwait(false)).FirstOrDefault()?.Trim() ?? string.Empty
                : string.Empty;
            var pathsFile = Path.Combine(inputs, name + ".paths");
            IReadOnlyList<string>? specs = File.Exists(pathsFile)
                ? [.. (await File.ReadAllLinesAsync(pathsFile, cancellationToken).ConfigureAwait(false)).Select(static l => l.Trim()).Where(static l => l.Length > 0)]
                : null;
            return new InstalledBinary(name, revision, specs);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new InstalledBinary(name, string.Empty, Paths: null) { Unreadable = true };
        }
    }
}
