using Aw.Kernel.Data;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Infrastructure.Sandbox;

internal static partial class RunAreaPreparer
{
    private static readonly string[] _macOsRealGitPaths =
    [
        "/opt/homebrew/bin/git",
        "/usr/local/bin/git",
        "/Library/Developer/CommandLineTools/usr/bin/git",
        "/Applications/Xcode.app/Contents/Developer/usr/bin/git",
    ];

    private static readonly string[] _macOsRealMktempPaths = ["/usr/bin/mktemp", "/bin/mktemp"];

    // why: the shims exec absolute paths, resolved here from the PATH the plan gives the box (its host part is bound, so a path found now is visible inside); heavy is the
    // `bin-r1b` entry the planner puts second, and only that one. No heavy means no shim at all (an exec of a missing wrapper would break every build), and a tool not on the host gets none:
    // the box then has no such tool, as before.
    private static void WriteShims(SandboxPlan plan, string shimsDirectory)
    {
        WriteMacOsGitShim(plan, shimsDirectory);
        WriteMacOsMktempShim(plan, shimsDirectory);
        var entries = PathEntries(plan);
        var heavy = HeavyOf(entries);
        if (heavy is null)
        {
            return;
        }

        var hostDirectories = HostDirectories(plan, shimsDirectory);
        var real = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var tool in SandboxShims.Tools)
        {
            if (hostDirectories.Select(d => Path.Combine(d, tool)).FirstOrDefault(ExecutableFiles.IsExecutable) is { } found)
            {
                real[tool] = found;
            }
        }

        SandboxShims.Write(shimsDirectory, real, heavy);
    }

    // why: Apple's /usr/bin/git is an xcrun shim that creates xcrun_db-* files inside the denied per-user DARWIN_USER_TEMP_DIR;
    // pointing shims/git directly at the real git binary bypasses xcrun cleanly for every canary and launched agent.
    private static void WriteMacOsGitShim(SandboxPlan plan, string shimsDirectory)
    {
        if (plan.Mechanism != SandboxMechanism.Seatbelt || !OperatingSystem.IsMacOS())
        {
            return;
        }

        var realGit = _macOsRealGitPaths.FirstOrDefault(ExecutableFiles.IsExecutable);
        if (realGit is null)
        {
            return;
        }

        var quoted = $"'{realGit.Replace("'", "'\\''", StringComparison.Ordinal)}'";
        WriteIfDifferent(Path.Combine(shimsDirectory, "git"), "#!/bin/sh\nexec " + quoted + " \"$@\"\n");
    }

    // why: macOS mktemp falls back to DARWIN_USER_TEMP_DIR (/private/var/folders/.../T, denied by Seatbelt) whenever a child process strips TMPDIR;
    // pinning TMPDIR inside shims/mktemp keeps every skill and script inside the launch's writable Seatbelt temp dir.
    private static void WriteMacOsMktempShim(SandboxPlan plan, string shimsDirectory)
    {
        if (plan.Mechanism != SandboxMechanism.Seatbelt || !OperatingSystem.IsMacOS())
        {
            return;
        }

        var tempDir = plan.Environment.LastOrDefault(e => string.Equals(e.Name, "TMPDIR", StringComparison.Ordinal))?.Value;
        var realMktemp = _macOsRealMktempPaths.FirstOrDefault(ExecutableFiles.IsExecutable);
        if (string.IsNullOrEmpty(tempDir) || realMktemp is null)
        {
            return;
        }

        WriteIfDifferent(Path.Combine(shimsDirectory, "mktemp"), SandboxShims.MacOsMktempScript(realMktemp, tempDir));
    }

    // why: non-push Steps get no GitHub token file and no git credential helper; when the installed sindri binary is bound, shims/gh proxies strictly allowlisted read-only gh commands to the host.
    private static void WriteReadOnlyGithubShims(SandboxPlan plan, string shimsDirectory)
    {
        RemoveIfExists(Path.Combine(shimsDirectory, SandboxShims.CredentialHelperName));
        if (InstalledSindri(plan) is { } sindri)
        {
            WriteIfDifferent(Path.Combine(shimsDirectory, "gh"), SandboxShims.ReadOnlyGhScript(sindri));
        }
        else
        {
            RemoveIfExists(Path.Combine(shimsDirectory, "gh"));
        }
    }

    private static void RemoveIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    // why: the token file is in the launch's session home, which the plan carries as AW_SINDRI_HOME (rev 7); without it there is no token to point at, so no shim. gh needs no heavy,
    // and is looked up on the host PATH entries the same way the other tools are.
    private static void WriteGithubShims(SandboxPlan plan, string shimsDirectory)
    {
        if (plan.Environment.FirstOrDefault(e => string.Equals(e.Name, "AW_SINDRI_HOME", StringComparison.Ordinal))?.Value is not { Length: > 0 } sessionHome)
        {
            return;
        }

        var realGh = HostDirectories(plan, shimsDirectory).Select(d => Path.Combine(d, "gh")).FirstOrDefault(ExecutableFiles.IsExecutable);
        SandboxShims.WriteGithub(shimsDirectory, realGh, SessionHomePaths.GhTokenFile(sessionHome));
    }
}
