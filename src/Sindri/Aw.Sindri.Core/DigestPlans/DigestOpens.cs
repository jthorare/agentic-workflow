using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.NeedsYou;

namespace Aw.Sindri.Core.DigestPlans;

/// <summary>
/// What waits on the owner (issue 5255), read from the two lists the app shows: the open and snoozed Home rows and the needs-you rows. A decision Home took from a needs-you row is listed once.
/// Workflow notes, messages and reviews with no decision behind them are not in a digest; they stay where they are.
/// </summary>
public static class DigestOpens
{
    /// <summary>The route of a Home row with no page of its own: Home, with its Needs you panel open.</summary>
    public const string HomeRoute = "home/needs-you";

    private const string ServiceFailure = "failure:service:";

    /// <summary>The decisions and failures of both lists.</summary>
    /// <param name="home">The open and snoozed Home rows.</param>
    /// <param name="needsYou">The needs-you rows.</param>
    /// <returns>Each one once.</returns>
    public static IReadOnlyList<DigestOpen> Of(IReadOnlyList<HomeRow> home, IReadOnlyList<NeedsYouRow> needsYou)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(needsYou);
        var listed = needsYou.DistinctBy(static r => r.Id.Value, StringComparer.Ordinal).ToDictionary(static r => r.Id.Value, StringComparer.Ordinal);
        var onHome = home.SelectMany(static r => r.Decision?.Surfaces ?? []).Select(static s => s.Ref).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. home.Where(static r => IsDecision(r) || r.Kind == HomeKind.RunFailed).Select(r => OfHome(r, listed)),
            .. needsYou.Where(r => !onHome.Contains(r.Id.Value) && (IsDecision(r.Kind) || IsFailure(r.Kind))).Select(OfNeedsYou),
        ];
    }

    private static bool IsDecision(HomeRow row) =>
        row.Decision is { } decision ? decision.AnsweredOn is null : row.Kind is HomeKind.Decision or HomeKind.Question or HomeKind.AgentAsking;

    private static bool IsDecision(NeedsYouKind kind) =>
        kind is NeedsYouKind.Decision or NeedsYouKind.Question or NeedsYouKind.Park or NeedsYouKind.Profile or NeedsYouKind.Setup or NeedsYouKind.Recipe or NeedsYouKind.AgentBack;

    private static bool IsFailure(NeedsYouKind kind) => kind is NeedsYouKind.Failure or NeedsYouKind.Connection;

    private static DigestOpen OfHome(HomeRow row, Dictionary<string, NeedsYouRow> listed)
    {
        if (row.Kind == HomeKind.RunFailed)
        {
            var run = HomeRunRows.RunOf(row.Id);
            return new DigestOpen(row.Id.Value, Mark(row.Id.Value, Stamp(row.Since)), FailureOf(row, run), row.Title, row.Repo, Project: null, row.Since,
                run is { } shown ? NeedsYouRoutes.WorkflowRun(shown) : HomeRoute);
        }

        // why: a surface that is a needs-you row knows the page that answers it; any other decision opens Home, where the row has its answer
        var route = row.Decision?.Surfaces.Select(s => listed.GetValueOrDefault(s.Ref)?.Open.Route).FirstOrDefault(static r => r is not null);
        return new DigestOpen(row.Id.Value, Mark(row.Id.Value, row.Decision?.Digest ?? Stamp(row.Since)), FailureOf: null, row.Title, row.Repo, row.Decision?.Project, row.Since, route ?? HomeRoute);
    }

    // why: the scheduled runs of a workflow do one job, so they share a key and a later success ends them; any other run, or one whose row does not say what started it, is a failure of its own
    private static string FailureOf(HomeRow row, WorkflowRunId? run) =>
        run is { } failed && row.Facts.Any(static f => f.Kind == HomeFactKind.From && DigestOutcome.IsSchedule(f.Text)) ? DigestOutcome.WorkflowKey(failed) : row.Id.Value;

    private static DigestOpen OfNeedsYou(NeedsYouRow row)
    {
        var id = row.Id.Value;
        var failed = id.StartsWith(ServiceFailure, StringComparison.Ordinal) ? DigestOutcome.ServiceKey(id[ServiceFailure.Length..]) : id;
        return new DigestOpen(id, Mark(id, Stamp(row.Since)), IsFailure(row.Kind) ? failed : null, row.Title, row.Repo, Project: null, row.Since, row.Open.Route);
    }

    private static string Stamp(DateTimeOffset since) => since.UtcTicks.ToString(CultureInfo.InvariantCulture);

    private static string Mark(string id, string version) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(id + '\u001f' + version)))[..16];
}
