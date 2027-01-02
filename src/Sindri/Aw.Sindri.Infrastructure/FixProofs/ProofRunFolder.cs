namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>The folders of one run of a proof command, outside Sindri's own. Disposing it removes them.</summary>
internal sealed class ProofRunFolder : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("sindri-proof-").FullName;   // only this user may enter it

    internal ProofRunFolder()
    {
        OwnerOnly.EnsureDirectory(Written);
    }

    /// <summary>The pull request's head.</summary>
    internal string Head => Path.Combine(_root, "head");

    /// <summary>The commit that the pull request started from; only a benchmark has it.</summary>
    internal string Base => Path.Combine(_root, "base");

    /// <summary>Where the command writes its pack and pictures.</summary>
    internal string Written => Path.Combine(_root, "out");

    /// <summary>The accepted pictures, which the command can only read.</summary>
    internal string Baselines => Path.Combine(_root, "baselines");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Baselines) && !OperatingSystem.IsWindows())
            {
                // why: a file can't be removed from a folder that can't be written
                File.SetUnixFileMode(Baselines, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            Directory.Delete(_root, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a file the command still holds stays behind; the folder's name is never used again
        }
    }
}
