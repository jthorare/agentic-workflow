using System.Diagnostics;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Launching;

/// <summary>Doctor's launcher rows (launcher spec section 4): the viewer and the config file, each entry's resolved bin and the Steps that would park, a tmux that can't run an agent, and the opens of the last 30 days.</summary>
/// <param name="setup">The box-local catalog and viewer report.</param>
/// <param name="launches">The launches projection.</param>
/// <param name="targets">The last probe of the viewer, host and agents.</param>
/// <param name="host">The tmux session host, asked anew so that the row goes as soon as tmux is repaired.</param>
/// <param name="clock">Now.</param>
/// <param name="timer">Takes each part's elapsed time (#3390), the same sink as the launcher's own parts; null records nothing.</param>
internal sealed class LauncherDoctorChecks(ILaunchSetup setup, ILaunchViews launches, LaunchTargetsReader targets, ISessionHost host, TimeProvider clock, IPartTimer? timer = null) : IDoctorChecks
{
    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var facts = await host.Probe(cancellationToken).ConfigureAwait(false);
        timer?.Took("Launcher.tmux", watch.ElapsedMilliseconds);
        var rows = await Launcher(cancellationToken).ConfigureAwait(false);
        return facts.Present ? rows : [Tmux(facts), .. rows];
    }

    private async ValueTask<IReadOnlyList<DoctorCheck>> Launcher(CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var shown = await setup.Show(only: null, cancellationToken).ConfigureAwait(false);
        timer?.Took("Launcher.show", watch.ElapsedMilliseconds);
        if (shown.IsError)
        {
            return [new DoctorCheck("launcher", CheckState.Fail, shown.Error.Message, "sindri launch show")];
        }

        var report = shown.Value;
        watch.Restart();
        var rows = await launches.Since(clock.GetUtcNow() - LaunchAdoption.Window, cancellationToken).ConfigureAwait(false);
        timer?.Took("Launcher.since", watch.ElapsedMilliseconds);
        watch.Restart();
        var probed = await targets.Read(cancellationToken).ConfigureAwait(false);
        timer?.Took("Launcher.targets", watch.ElapsedMilliseconds);
        var now = clock.GetUtcNow();
        var facts = Facts(probed.IsError ? null : probed.Value.ProbedAt, (probed.IsError, rows.IsError), rows.IsError ? [] : rows.Value, now);
        var checks = new List<DoctorCheck>
        {
            Viewer(report, facts),
            Agents(report),
            new("launcher:adoption", CheckState.Ok, rows.IsError ? "the launches view couldn't be read" : LaunchAdoption.Line(rows.Value), Fix: null),
        };
        if (!rows.IsError && StalledLaunches.Find(rows.Value, now) is { Count: > 0 } stalled)
        {
            checks.Add(Stalled(stalled));
        }

        return checks;
    }

    /// <summary>tmux can't run an agent: the card's own words. A slow answer only warns, because the next start may work.</summary>
    private static DoctorCheck Tmux(HostFacts facts)
    {
        var problem = TmuxProblem.Of(facts.Problem, OperatingSystem.IsMacOS());
        return new DoctorCheck("launcher:tmux", problem.Fix is null ? CheckState.Warn : CheckState.Fail, problem.What + (facts.Version is { } found ? $" Found: {found}." : string.Empty), problem.Fix ?? "sindri doctor");
    }

    /// <summary>The warning for agent sessions that sat idle and were ended with no report, and whose Step no retry took over (issue #1265).</summary>
    private static DoctorCheck Stalled(IReadOnlyList<StalledLaunch> stalled)
    {
        var named = stalled.Select(static s => s.Launch.Value + " on " + s.Instance.Value + (s.State is { } state ? " (" + state + ")" : string.Empty));
        var count = stalled.Count == 1 ? "1 agent session" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{stalled.Count} agent sessions");
        return new DoctorCheck("launcher:stalled", CheckState.Warn, count + " went idle with no report and was ended: " + string.Join("; ", named), "sindri workflow status " + stalled[0].Instance.Value);
    }

    /// <summary>The three facts "run `sindri doctor`" in the launch copy leads to (UI spec E-1): when the targets were last probed, how many requests ran past their deadline, and the last failure's code.</summary>
    private static string Facts(DateTimeOffset? probedAt, (bool Probe, bool Launches) unreadable, IReadOnlyList<LaunchRow> rows, DateTimeOffset now)
    {
        var probe = unreadable.Probe ? "probe unreadable" : probedAt is { } at ? $"probed {Age(now - at)} ago" : "not probed yet";
        if (unreadable.Launches)
        {
            return probe + "; launches unreadable";
        }

        var late = rows.Count(row => row.State == LaunchState.Requested && now - row.RequestedAt >= LaunchRules.Deadline);
        var last = rows.Where(static row => row is { State: LaunchState.Failed, Code: not null }).OrderByDescending(static row => row.OutcomeAt).FirstOrDefault()?.Code;
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{probe}; {late} request(s) past their deadline; last failure {last ?? "none"}");
    }

    private static string Age(TimeSpan span) => span < TimeSpan.FromMinutes(1)
        ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{(int)span.TotalSeconds} s")
        : span < TimeSpan.FromHours(1)
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{(int)span.TotalMinutes} min")
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{(int)span.TotalHours} h");

    private static DoctorCheck Viewer(LaunchShowReport report, string facts) => report.Problems.Count > 0
        ? new DoctorCheck("launcher", CheckState.Warn, string.Join("; ", report.Problems) + "; " + facts, "sindri launch show")
        : string.Equals(report.TerminalSource, "file", StringComparison.Ordinal)
            ? new DoctorCheck("launcher", CheckState.Ok, $"viewer {report.Terminal} from {report.ConfigPath}; {facts}", Fix: null)
            : new DoctorCheck("launcher", CheckState.Ok, $"no launcher.json at {report.ConfigPath}; this box's viewer is {report.Terminal} (sindri launch init writes it); {facts}", Fix: null);

    private static DoctorCheck Agents(LaunchShowReport report)
    {
        var lines = report.Entries.Select(static e => $"{e.Id.Value} ({e.Source.ToString().ToLowerInvariant()}): {e.ResolvedBin ?? "not on the login PATH"}").ToList();
        var parked = report.Entries.Where(static e => e.ParkLine is not null).Select(static e => e.ParkLine).OfType<string>().ToList();
        var missing = report.Entries.Any(static e => e.ResolvedBin is null);
        var detail = string.Join("; ", lines) + (parked.Count == 0 ? string.Empty : "; " + string.Join("; ", parked));
        return new DoctorCheck("launcher:agents", missing || parked.Count > 0 ? CheckState.Warn : CheckState.Ok, detail, missing || parked.Count > 0 ? "sindri launch show" : null);
    }
}
