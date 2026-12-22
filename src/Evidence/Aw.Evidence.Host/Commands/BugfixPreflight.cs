using Aw.Evidence.Features.Doctor;
using Aw.Kernel.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Evidence.Host.Commands;

/// <summary>
/// A bugfix run (AW_RESULT_SKILL=bugFixOrchestrator) drives only the healthy stack of the checkout it runs in: UI_EVIDENCE_WORKTREE
/// names that checkout, doctor passes for its slot, and the run goes to the slot's host. Anything else is a missing prerequisite,
/// reported before a lock is taken or a browser starts.
/// </summary>
internal static class BugfixPreflight
{
    private const string Prefix = "preflight: ";
    private const string Blocked =
        "preflight blocked: a prerequisite is missing, so the product was not tested. Fix it, then run the same command again (bugfix-state resume)";

    internal static bool Applies =>
        string.Equals(Environment.GetEnvironmentVariable("AW_RESULT_SKILL"), "bugFixOrchestrator", StringComparison.Ordinal);

    /// <summary>The slot's host to drive, or null after writing why the run is blocked to stderr.</summary>
    internal static async Task<string?> HostAsync(string? requested, IServiceProvider services, CancellationToken cancellationToken)
    {
        var worktree = Environment.GetEnvironmentVariable(WorktreeArgument.Variable);
        if (string.IsNullOrWhiteSpace(worktree) || !Path.IsPathFullyQualified(worktree))
        {
            return Refuse($"set {WorktreeArgument.Variable} to the absolute path of the checkout this run is in");
        }

        worktree = Path.TrimEndingDirectorySeparator(worktree);
        if (!RunsIn(worktree))
        {
            return Refuse($"{WorktreeArgument.Variable}={worktree} is not the checkout this run is in");
        }

        var doctor = services.GetRequiredService<IService<DoctorRequest, DoctorResponse>>();
        var result = await doctor.Handle(new DoctorRequest(worktree), cancellationToken).ConfigureAwait(false);
        if (result.IsError)
        {
            return Refuse($"{result.Error.Code} {result.Error.Message}");
        }

        if (result.Value is not { Healthy: true, Slot: { } slot })
        {
            return Refuse([.. result.Value.Failures]);
        }

        return requested is null || string.Equals(requested.TrimEnd('/'), slot.Host, StringComparison.Ordinal)
            ? slot.Host
            : Refuse($"--host {requested} is not this checkout's stack: drop it, or pass {slot.Host}");
    }

    // A directory between the working directory and the worktree that has its own .git is another checkout, nested in this one.
    private static bool RunsIn(string worktree)
    {
        for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
        {
            if (string.Equals(directory.FullName, worktree, StringComparison.Ordinal))
            {
                return true;
            }

            if (WorktreeArgument.IsCheckoutRoot(directory.FullName))
            {
                return false;
            }
        }

        return false;
    }

    private static string? Refuse(params string[] reasons)
    {
        foreach (var reason in reasons)
        {
            CommandOutput.Message(Prefix + reason);
        }

        CommandOutput.Message(Blocked);
        return null;
    }
}
