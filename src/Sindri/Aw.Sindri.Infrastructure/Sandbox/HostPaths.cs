namespace Aw.Sindri.Infrastructure.Sandbox;

/// <summary>IHostPaths over the file system.</summary>
internal sealed class HostPaths : IHostPaths
{
    /// <inheritdoc />
    public HostPathKind KindOf(string path) =>
        Directory.Exists(path) ? HostPathKind.Directory : Path.Exists(path) ? HostPathKind.File : HostPathKind.Missing;

    /// <inheritdoc />
    public int? Uid() => CgroupControllers.UidFrom(ReadText("/proc/self/status"));

    /// <inheritdoc />
    public string? ReadText(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public string Resolve(string path)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var current = "/";
        for (var i = 0; i < segments.Length; i++)
        {
            var next = current.TrimEnd('/') + "/" + segments[i];
            var info = new DirectoryInfo(next);
            current = i < segments.Length - 1 && info.LinkTarget is not null ? info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? next : next;
        }

        return current;
    }

    /// <inheritdoc />
    public string? Real(string path) => RealPath.Of(path) is { } real && (Path.Exists(real) || !HasDeadLink(path)) ? real.TrimEnd('/') is { Length: > 0 } clean ? clean : "/" : null;

    // Path.Exists says yes to a link whose target is gone, so the target is asked. A missing path is fine (/run/podman on a box without it); a link to a missing target is not: what it names may appear while the box runs.
    private static bool HasDeadLink(string path)
    {
        for (var part = path; part is { Length: > 1 }; part = Path.GetDirectoryName(part))
        {
            if (new FileInfo(part).LinkTarget is not null && !Path.Exists(RealPath.Of(part)))
            {
                return true;
            }
        }

        return false;
    }
}
