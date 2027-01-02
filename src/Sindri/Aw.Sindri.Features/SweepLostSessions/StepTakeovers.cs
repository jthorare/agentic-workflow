using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using SessionRef = Aw.Sindri.Core.Sessions.SessionRef;
using TerminalInputTimes = Aw.Sindri.Core.Sessions.TerminalInputTimes;

namespace Aw.Sindri.Features.SweepLostSessions;

/// <summary>Whether a person holds a launch's session (a takeover, or a terminal open on a resumed one), so the idle sweep leaves it alone.</summary>
/// <param name="views">The 'launches' view: the instance a launch belongs to.</param>
/// <param name="instances">Reads the instance, to see whether a person took it over.</param>
/// <param name="files">The per-launch files: the marker the engine leaves while a person holds a graph node's session (PR 7); null in a test that has none.</param>
/// <param name="host">The sessions, to see whether a terminal is open on one; null in a test that has none.</param>
/// <param name="launcher">Stops a session; null in a test that has none.</param>
/// <param name="terminals">Which sessions a person has open in the app or on the phone.</param>
/// <param name="skills">The column skills without an outcome; null in a test that has none.</param>
internal sealed class StepTakeovers(
    ILaunchViews views, IInstanceReader instances, ILaunchFiles? files = null, ISessionHost? host = null, ILauncher? launcher = null,
    TerminalInputTimes? terminals = null, IUnreportedColumnSkills? skills = null)
{
    private static readonly TimeSpan _shownFor = TimeSpan.FromMinutes(30);

    /// <summary>Whether a person holds the Step's instance, or it can't be read now: either way the session is left alone this sweep. A launch with no instance and no run (attended) is never touched.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>True when the session is to be left alone.</returns>
    public async ValueTask<bool> Held(LaunchId launch, CancellationToken cancellationToken)
    {
        // why: a graph node's session a person holds (the takeover paused the node's timeout), or a 'run_skill' session that asked its owner and sits idle at its prompt by design (#4915)
        if (files?.TakenOver(launch) == true || files?.OwnerWaiting(launch) == true)
        {
            return true;
        }

        var row = await views.Get(launch, cancellationToken).ConfigureAwait(false);
        return row.IsError || (row.Value is { } found && await HeldAs(found, launch, cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<bool> HeldAs(LaunchRow row, LaunchId launch, CancellationToken cancellationToken)
    {
        if (Shown(row, launch))
        {
            return true;
        }

        // why: a session outside a Step is a person's own, or a card's agent: it has no report to remind it of (issues 6682, 6086). The one a wake
        // resumed is nobody's, unless somebody has a terminal open on it: it ends as idle like a step's (issue 6752)
        if (row is { Step: { Instance: null, Run: null } })
        {
            return row.Resumes is null || await Open(launch, cancellationToken).ConfigureAwait(false)
                || await Unreported(launch, cancellationToken).ConfigureAwait(false);
        }

        return row.Step.Instance is { } address && await TakenOver(address, cancellationToken).ConfigureAwait(false);
    }

    // why: an agent that is to report its column's skill is reminded, and its card told, before its session ends (IdleCardAgents)
    private async ValueTask<bool> Unreported(LaunchId launch, CancellationToken cancellationToken) =>
        skills is not null && await skills.Of([launch], cancellationToken).ConfigureAwait(false) is not { IsError: false, Value.Count: 0 };

    /// <summary>Whether a person is at a card agent's session: they took it over, were asked by it, or looked at its terminal a short while ago.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True also when the launch can't be read.</returns>
    public async ValueTask<bool> Attended(LaunchId launch, CancellationToken cancellationToken) =>
        files?.TakenOver(launch) == true || files?.OwnerWaiting(launch) == true
        || await views.Get(launch, cancellationToken).ConfigureAwait(false) is not { IsError: false, Value: { } row } || Shown(row, launch);

    // why: a person may be about to type where they look, so an open terminal keeps the agent for a while after its turn or their last key
    private bool Shown(LaunchRow row, LaunchId launch) =>
        row.ResumableId is { } conversation && terminals?.Keeps(new SessionRef(row.Target, conversation), launch, files?.TurnEndedAt(launch), _shownFor) == true;

    private async ValueTask<bool> TakenOver(InstanceAddress address, CancellationToken cancellationToken)
    {
        var instance = await instances.Get(address, cancellationToken).ConfigureAwait(false);
        return instance.IsError || instance.Value.TakenOverBy is not null;
    }

    /// <summary>Whether somebody has a terminal open on the session.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True also when no host can say.</returns>
    public async ValueTask<bool> Open(LaunchId launch, CancellationToken cancellationToken) =>
        host is null || await host.AttachedClients(new HostRef(HostKind.Tmux, LaunchSessionName.For(launch)), cancellationToken).ConfigureAwait(false) > 0;

    /// <summary>Whether a wake started the launch: a resumed conversation with no Step, so no run ends its session and it has no workflow to report to.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>False also when the launch can't be read.</returns>
    public async ValueTask<bool> Woken(LaunchId launch, CancellationToken cancellationToken) =>
        await views.Get(launch, cancellationToken).ConfigureAwait(false) is { IsError: false, Value: { Resumes: not null, Step: { Instance: null, Run: null } } };

    /// <summary>Stops the session of a woken launch that ended as idle, which frees its memory. A stop that fails is tried again by the next wake, before it starts anything.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the stop.</param>
    /// <returns>The task.</returns>
    public async ValueTask Stop(LaunchId launch, CancellationToken cancellationToken)
    {
        if (launcher is not null)
        {
            _ = await launcher.Stop(launch, cancellationToken).ConfigureAwait(false);
        }
    }
}
