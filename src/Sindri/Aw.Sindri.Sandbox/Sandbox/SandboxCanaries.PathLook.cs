using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Infrastructure.Sandbox;

/// <summary>The 'path-look' canary (<see cref="SandboxCanaries"/>, continued).</summary>
internal static partial class SandboxCanaries
{
    // The folders of the files the agent is really given; 'sindri sandbox check' has no command line, so it looks at where a launch puts them.
    private static IEnumerable<SandboxCanary> PathLooks(SandboxPlan plan, bool seatbelt)
    {
        if (!seatbelt)
        {
            return [];
        }

        if (plan.AgentFiles is { Count: > 0 } files)
        {
            return files.Select(f => Path.GetDirectoryName(f)!)   // why: every entry is a rooted file path, so it has a folder
                .Distinct(StringComparer.Ordinal).Select(PathLook);
        }

        return RunAreaPreparer.RunAreaOf(plan) is { } area ? [PathLook(SandboxPaths.SeatbeltAgentFiles(area))] : [];
    }

    /// <summary>Claude Code examines every folder above its '--settings' file and won't read one under a folder it can't (issue 6167): a stat of each, from <paramref name="folder"/> up to the root.</summary>
    /// <param name="folder">The folder of the agent's files.</param>
    /// <returns>The canary.</returns>
    internal static SandboxCanary PathLook(string folder) =>
        new(SandboxReasons.PathLook, Prelude + $"d={Quote(folder)}\nwhile :; do stat \"$d\" >/dev/null 2>&1 || fail \"cannot examine $d, a folder above the agent's settings file\"; [ \"$d\" = / ] && break; d=$(dirname \"$d\"); done\nexit 0\n");
}
