using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Infrastructure.Build;

/// <summary>
/// IInstalledBinaries over $AW_STATE_DIR/bin/cs/current/inputs: one &lt;name&gt;.rev per binary (its first line is the commit), and its
/// &lt;name&gt;.paths when the install wrote one (one git pathspec per line; blank lines are not pathspecs, since an empty one matches the whole tree).
/// </summary>
/// <param name="inputs">The build's inputs directory.</param>
internal sealed class DirectoryInstalledBinaries(string inputs) : IInstalledBinaries
{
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
            foreach (var rev in Directory.EnumerateFiles(inputs, "*.rev"))
            {
                var name = Path.GetFileNameWithoutExtension(rev);
                var revision = (await File.ReadAllLinesAsync(rev, cancellationToken).ConfigureAwait(false)).FirstOrDefault()?.Trim() ?? string.Empty;
                var pathsFile = Path.Combine(inputs, name + ".paths");
                IReadOnlyList<string>? specs = File.Exists(pathsFile)
                    ? [.. (await File.ReadAllLinesAsync(pathsFile, cancellationToken).ConfigureAwait(false)).Select(static l => l.Trim()).Where(static l => l.Length > 0)]
                    : null;
                found.Add(new InstalledBinary(name, revision, specs));
            }

            return found.OrderBy(static b => b.Name, StringComparer.Ordinal).ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return MetaErrors.HostUnreadable.With($"the installed build's inputs at {inputs} can't be read: {e.Message}");
        }
    }
}
