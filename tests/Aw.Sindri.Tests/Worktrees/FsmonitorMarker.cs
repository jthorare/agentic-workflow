using Aw.Kernel.Testing;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>A repo whose config names an fsmonitor program that leaves a marker file when git starts it.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
internal static class FsmonitorMarker
{
    /// <summary>Names the program in <paramref name="repo"/>'s config; the program and its marker go in <paramref name="folder"/>.</summary>
    /// <returns>The marker's path: there once the program ran.</returns>
    internal static async Task<string> Set(TempGitRepo repo, string folder)
    {
        var marker = Path.Combine(folder, "fsmonitor-ran");
        var script = Path.Combine(folder, "fsmonitor.sh");
        _ = ExecutableScript.Write(script, $"touch '{marker}'\n", "/usr/bin/env bash");
        _ = await repo.Git("config", "core.fsmonitor", script);
        return marker;
    }
}
