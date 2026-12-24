using Aw.Kernel;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox.Credentials;

namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>The pure plan builder (sandbox spec SB12): every adapter's Plan calls it and adds only its mechanism.</summary>
public static class SandboxPlanner
{
    private const int PlanVersion = 1;

    /// <summary>As <see cref="Build(SandboxMechanism, SandboxRequest)"/>, judging Sindri's places where their links lead.</summary>
    /// <param name="mechanism">The mechanism.</param>
    /// <param name="request">The request.</param>
    /// <param name="realPlace">Resolves every link of a path, or null when it can't.</param>
    /// <returns>The plan, or the refusal.</returns>
    public static Result<SandboxPlan> Build(SandboxMechanism mechanism, SandboxRequest request, Func<string, string?> realPlace)
    {
        ArgumentNullException.ThrowIfNull(realPlace);
        return Planned(mechanism, request, realPlace);
    }

    /// <summary>Builds the plan for one launch.</summary>
    /// <param name="mechanism">The mechanism of the calling adapter.</param>
    /// <param name="request">The launch.</param>
    /// <returns>The plan, or SND-LAUNCH-015 (can't be confined to this policy), -016 (the plan itself is unsafe) or -017 (the login is not from the chosen source).</returns>
    /// <exception cref="ArgumentException">A Step request carries no StepPolicy, or an attended one carries one: a programming error.</exception>
    public static Result<SandboxPlan> Build(SandboxMechanism mechanism, SandboxRequest request) => Planned(mechanism, request, static path => path);

    private static Result<SandboxPlan> Planned(SandboxMechanism mechanism, SandboxRequest request, Func<string, string?> realPlace)
    {
        ArgumentNullException.ThrowIfNull(request);
        RequireConsistentKind(request);

        var c = PlanContext.From(request);
        if (PlanChecks.Validate(c) is { } refusal)
        {
            return refusal;
        }

        var mounts = LinkedPaths.Close(PlanMounts.Build(c), request.Host);
        if (mounts.IsError)
        {
            return mounts.Error;
        }

        var hooks = HookPermissionPolicy.ForSession(request.Host.InstalledHooks);
        var linux = new SandboxPlan(
            PlanVersion,
            mechanism,
            string.Empty,
            request.Attended,
            request.Launch,
            request.Paths.Worktree,
            request.RunNamespace,
            request.Paths.RunDirectory,
            mounts.Value,
            Network(request, c),
            PlanEnvironment.Build(c),
            c.Limits,
            c.Github,
            c.Login,
            request.Settings?.Inner ?? SandboxDefaults.Inner,
            PlanEnvironment.Git(c),
            PlanPolicy.Build(c, hooks),
            hooks)
        {
            AllowedPushBranch = c.Github.EnablesPush() && Launch.PrReference.IsAllowedPushTarget(request.AllowedPushBranch) ? request.AllowedPushBranch : null,
        };
        return ForMechanism(linux, c, realPlace);
    }

    private static Result<SandboxPlan> ForMechanism(SandboxPlan linux, PlanContext c, Func<string, string?> realPlace)
    {
        var mechanism = linux.Mechanism;
        var plan = mechanism == SandboxMechanism.Seatbelt ? SeatbeltPlan.Rewrite(linux, c) : linux;
        if (mechanism == SandboxMechanism.Seatbelt && (SeatbeltPlan.Places(linux, plan, c, realPlace) ?? SeatbeltPlan.Check(plan, c.RunArea, c.SessionHome, StagedLoginDirectory(c))) is { } unsafePlan)
        {
            return unsafePlan;
        }

        return plan with { PlanHash = PlanHasher.Hash(plan, PerLaunchPaths(c.Request)) };
    }

    // why: SeatbeltPlan.AddRemappedLoginLink places symlinks for read-only owner login entries inside this launch's own OwnerCopy login directory; only that exact per-launch path is safe to replace slots under.
    private static string? StagedLoginDirectory(PlanContext c)
    {
        if (c.Request.Login is not { Source: ModelLoginSource.OwnerCopy } login)
        {
            return null;
        }

        var expected = $"{c.Request.Host.SindriHome}/launches/{c.Request.Launch.Value}/login";
        return string.Equals(login.Handle.Value, expected, StringComparison.Ordinal) ? expected : null;
    }

    private static PlanNetwork Network(SandboxRequest request, PlanContext c)
    {
        var profileMode = request.Settings?.Network?.Mode;
        var (mode, until) = request.Learn is { } learn
            ? LearnWindow.Decide(profileMode, learn.History, learn.Now)
            : (profileMode ?? SandboxDefaults.Network, null);
        var upstream = request.InferencePort is null ? null : HostGroups.InferenceHost(request.Target.Value);
        var groups = upstream is null ? c.Groups : [.. c.Groups.Select(group => group with
        {
            Hosts = [.. group.Hosts.Where(host => !string.Equals(host, upstream, StringComparison.OrdinalIgnoreCase))],
        })];
        return new PlanNetwork(mode, groups, request.Net.SindriPort, request.Net.ProxyPort, request.Net.NetDir, until)
        {
            InferencePort = request.InferencePort,
            InferenceHost = upstream,
        };
    }

    private static void RequireConsistentKind(SandboxRequest request)
    {
        if (!request.Attended && request.Policy is null)
        {
            throw new ArgumentException("A Step launch carries its StepPolicy; only an attended session has none.", nameof(request));
        }

        if (request.Attended && request.Policy is not null)
        {
            throw new ArgumentException("An attended session has no StepPolicy: a Step launched with the attended flag is a mistake.", nameof(request));
        }
    }

    /// <summary>A resume or reopen reuses the stored plan; a missing plan is refused (SB1).</summary>
    /// <param name="stored">The stored plan, or null when it is gone.</param>
    /// <returns>The plan, or SND-LAUNCH-015 'no-stored-plan'.</returns>
    public static Result<SandboxPlan> FromStored(SandboxPlan? stored) =>
        stored is null ? SandboxRefusal.For(SindriErrors.LaunchUnconfinable, SandboxReasons.NoStoredPlan, "the stored plan is gone") : stored;

    private static List<(string Placeholder, string Path)> PerLaunchPaths(SandboxRequest request)
    {
        var paths = request.Paths;
        List<(string, string)> replace =
        [
            ("$RUN_DIR", paths.RunDirectory),
            ("$RUN_AREA", paths.RunArea),
            ("$RUN_NS", request.RunNamespace),
            ("$NET", request.Net.NetDir),
            ("$LAUNCH", request.Launch.Value),
        ];
        if (paths.Worktree is { } worktree)
        {
            replace.Add(("$WORKTREE", worktree));
            replace.Add(("$WORKTREE_NAME", worktree[(worktree.LastIndexOf('/') + 1)..]));
        }

        return replace;
    }
}
