using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;

namespace Aw.Sindri.Infrastructure.Sandbox.Launch;

/// <summary>What the Step's policy step gave the launch: the extra arguments its form takes under a sandbox, and the policy file's move to where the sandbox shows it.</summary>
/// <param name="Args">The arguments to add right after the program (a sandboxed Codex Step's '-c' overrides, which the CLI takes before its prompt and subcommand); empty for most forms.</param>
/// <param name="From">The policy file's path in the argv the launcher built, or null when no file moved.</param>
/// <param name="To">Where the file is now (<see cref="FolderFor"/>): every <paramref name="From"/> in the argv becomes this.</param>
internal sealed record PolicyFiles(IReadOnlyList<string> Args, string? From = null, string? To = null)
{
    /// <summary>No extra arguments and no file.</summary>
    internal static PolicyFiles None { get; } = new([]);

    /// <summary>Gets where the files on the agent's command line go: the session home, except on Seatbelt (<see cref="SandboxPaths.SeatbeltAgentFiles"/>).</summary>
    /// <param name="plan">The launch's plan.</param>
    /// <param name="sessionHome">The launch's session home.</param>
    /// <returns>The folder.</returns>
    internal static string FolderFor(SandboxPlan plan, string sessionHome) =>
        plan.Mechanism == SandboxMechanism.Seatbelt && RunAreaPreparer.RunAreaOf(plan) is { } area ? SandboxPaths.SeatbeltAgentFiles(area) : sessionHome;

    /// <summary>Removes a launch's Seatbelt files folder. The run area outlives the launch (its stored plan is read later), so they go on their own.</summary>
    /// <param name="folder">The folder; a missing one is fine.</param>
    internal static void Remove(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // best effort, as for the session home
        }
    }

    /// <summary>Gets the argv with the policy file's path pointing at its new place and the extra arguments right after the program, ahead of any prompt (the entry's template puts the prompt before its Step forms, so the end of the argv is not safe).</summary>
    /// <param name="argv">The argv the launcher built.</param>
    /// <returns>The argv to wrap.</returns>
    internal IReadOnlyList<string> Apply(IReadOnlyList<string> argv)
    {
        ArgumentNullException.ThrowIfNull(argv);
        var moved = argv.Select(a => From is { } from && To is { } to ? a.Replace(from, to, StringComparison.Ordinal) : a).ToList();
        moved.InsertRange(Math.Min(1, moved.Count), Args);
        return moved;
    }
}
