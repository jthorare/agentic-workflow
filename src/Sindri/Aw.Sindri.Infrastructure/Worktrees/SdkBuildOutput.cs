using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>The folders the .NET SDK writes under 'artifacts/' when a repo sets UseArtifactsOutput.</summary>
internal sealed class SdkBuildOutput : IBuildOutput
{
    private const string Artifacts = "artifacts";
    private const string Marker = "obj";   // every build writes it

    // why obj comes last: it marks the output, so a delete that was cut off is found again
    private static readonly string[] _folders = ["bin", "publish", "package", Marker];

    public bool Has(string path) => IsFolder(Path.Combine(path, Artifacts)) && IsFolder(Path.Combine(path, Artifacts, Marker));

    public async ValueTask<bool> Delete(string path, CancellationToken cancellationToken)
    {
        if (!Has(path) || !await IsIgnored(path, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        try
        {
            var artifacts = Path.Combine(path, Artifacts);
            foreach (var folder in _folders.Select(f => Path.Combine(artifacts, f)).Where(IsFolder))
            {
                Directory.Delete(folder, recursive: true);   // a link inside goes, never what it points at
            }

            if (!Directory.EnumerateFileSystemEntries(artifacts).Any())
            {
                Directory.Delete(artifacts);
            }

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;   // boundary: a file in use or a read-only folder; the next pass tries again
        }
    }

    private static bool IsFolder(string path) => new DirectoryInfo(path) is { Exists: true, LinkTarget: null };

    private static async ValueTask<bool> IsIgnored(string path, CancellationToken cancellationToken)
    {
        var tracked = await GitProcess.Run(path, ["ls-files", "--", Artifacts], cancellationToken).ConfigureAwait(false);
        if (tracked.Exit != 0 || tracked.Output.Trim().Length > 0)
        {
            return false;
        }

        string[] query = ["check-ignore", "--quiet", "--", Artifacts + "/" + Marker + "/"];
        return (await GitProcess.Run(path, query, cancellationToken).ConfigureAwait(false)).Exit == 0;
    }
}
