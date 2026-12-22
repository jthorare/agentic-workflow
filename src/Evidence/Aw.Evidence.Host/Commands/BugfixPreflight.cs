using System.Globalization;
using Aw.Evidence.Core.Guard;
using Aw.Evidence.Core.Settings;
using Aw.Evidence.Core.Stack;
using Aw.Evidence.Features.Doctor;
using Aw.Kernel.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Evidence.Host.Commands;

/// <summary>
/// A bugfix run (AW_RESULT_SKILL=bugFixOrchestrator) never drives another checkout's app. With worktree slots configured,
/// UI_EVIDENCE_WORKTREE names the checkout it runs in, doctor passes for its slot and the run goes to the slot's host. Without them
/// the run drives what any run drives, unless that port is served from a folder outside this checkout. A refusal comes before a
/// lock is taken or a browser starts.
/// </summary>
internal static class BugfixPreflight
{
    private const string Prefix = "preflight: ";
    private const string Blocked =
        "preflight blocked: a prerequisite is missing, so the product was not tested. Fix it, then run the same command again (bugfix-state resume)";

    internal static bool Applies =>
        string.Equals(Environment.GetEnvironmentVariable("AW_RESULT_SKILL"), "bugFixOrchestrator", StringComparison.Ordinal);

    /// <summary>Whether the run may go on, and the host to drive; when it may not, the reasons are already on stderr.</summary>
    internal static async Task<(bool Ready, string? Host)> CheckAsync(string? requested, IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<IEvidenceSettings>().Slots is null
            ? (await MainStackIsOursAsync(requested, services.GetRequiredService<IStackProbe>(), cancellationToken).ConfigureAwait(false), requested)
            : await SlotAsync(requested, services, cancellationToken).ConfigureAwait(false);

    private static async Task<bool> MainStackIsOursAsync(string? requested, IStackProbe probe, CancellationToken cancellationToken)
    {
        // A preview host is another deployment, and a --host that is no URL is the host guard's to refuse.
        if (!Uri.TryCreate(requested ?? HostGuard.DefaultOrigin, UriKind.Absolute, out var host) || !HostGuard.IsLocal(host.AbsoluteUri))
        {
            return true;
        }

        var listener = await probe.ListenerDirectoryAsync(host.Port, cancellationToken).ConfigureAwait(false);
        var served = listener.IsError ? null : listener.Value;
        if (listener.IsError || string.Equals(served, "/", StringComparison.Ordinal))
        {
            CommandOutput.Message(string.Create(CultureInfo.InvariantCulture, $"{Prefix}warning: the folder serving :{host.Port} could not be read; continuing"));
            return true;
        }

        var checkout = CheckoutRoot();
        return served is null || IsWithin(served, checkout)
            || Refuse(string.Create(CultureInfo.InvariantCulture, $":{host.Port} is served from {served}, not {checkout}: foreign stack, refusing to drive it"));
    }

    private static async Task<(bool Ready, string? Host)> SlotAsync(string? requested, IServiceProvider services, CancellationToken cancellationToken)
    {
        var worktree = Environment.GetEnvironmentVariable(WorktreeArgument.Variable);
        if (string.IsNullOrWhiteSpace(worktree) || !Path.IsPathFullyQualified(worktree))
        {
            return Blocks($"set {WorktreeArgument.Variable} to the absolute path of the checkout this run is in");
        }

        worktree = Path.TrimEndingDirectorySeparator(worktree);
        if (!IsWithin(Directory.GetCurrentDirectory(), worktree))
        {
            return Blocks($"{WorktreeArgument.Variable}={worktree} is not the checkout this run is in");
        }

        var doctor = services.GetRequiredService<IService<DoctorRequest, DoctorResponse>>();
        var result = await doctor.Handle(new DoctorRequest(worktree), cancellationToken).ConfigureAwait(false);
        if (result.IsError)
        {
            return Blocks($"{result.Error.Code} {result.Error.Message}");
        }

        if (result.Value is not { Healthy: true, Slot: { } slot })
        {
            return Blocks([.. result.Value.Failures]);
        }

        return requested is null || string.Equals(requested.TrimEnd('/'), slot.Host, StringComparison.Ordinal)
            ? (true, slot.Host)
            : Blocks($"--host is not this checkout's stack: drop it, or pass {slot.Host}");
    }

    private static string CheckoutRoot()
    {
        var current = Directory.GetCurrentDirectory();
        for (var directory = new DirectoryInfo(current); directory is not null; directory = directory.Parent)
        {
            if (WorktreeArgument.IsCheckoutRoot(directory.FullName))
            {
                return directory.FullName;
            }
        }

        return current;
    }

    // A folder between the start and the checkout that has its own .git is another checkout, nested in this one.
    private static bool IsWithin(string start, string checkout)
    {
        for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
        {
            if (string.Equals(directory.FullName, checkout, StringComparison.Ordinal))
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

    private static (bool Ready, string? Host) Blocks(params string[] reasons) => (Refuse(reasons), null);

    // Always false, so a check can end in it.
    private static bool Refuse(params string[] reasons)
    {
        foreach (var reason in reasons)
        {
            CommandOutput.Message(Prefix + reason);
        }

        CommandOutput.Message(Blocked);
        return false;
    }
}
