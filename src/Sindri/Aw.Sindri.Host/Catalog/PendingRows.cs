using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Missions;
using Aw.Sindri.Features.ProbeLaunchTargets;

namespace Aw.Sindri.Host.Catalog;

/// <summary>
/// The rows of API P3–P10a's actions whose phase has not flipped them yet, so the app and doctor can list them (P1 plan G7): UI status
/// 'pending:&lt;phase&gt;'. A row with no command type is registered before its phase ships; one with a type is built and served, and waits only for its
/// catalog flip to 'ready' (API P10a unit 13, which re-records the catalog golden the UI reads).
/// </summary>
internal static class PendingRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("ProbeLaunchTargets"), typeof(ProbeLaunchTargetsRequest), Variant: null, ActionClass.Job, ServiceGrants: [], NeedsTerminal: false, SelfAudited: false,
            Destructive: false, ReadsViews: false, Shortcut: null, "POST", "/sindri/launch/targets/probe", ShellRows.Form("sindri launch probe"), "ready"),
        new(ActionId.From("ImportMission"), typeof(ImportMissionRequest), Variant: null, ActionClass.Request, ServiceGrants: [], NeedsTerminal: false, SelfAudited: false,
            Destructive: false, ReadsViews: false, Shortcut: null, "POST", "/sindri/missions", ShellRows.Form("sindri mission import <dir>"), "pending:Missions"),   // missions spec: the route and verb ship with the mission events
        Mission("ApproveMission", typeof(ApproveMissionRequest), "POST", "/sindri/missions/{id}/approve", "sindri mission approve <id> --version <n>"),
        Mission("SetMissionMerge", typeof(SetMissionMergeRequest), "PUT", "/sindri/missions/{id}/merge", "sindri mission merge <id> [--stage <stage>] [--wave <n>] [--on-its-own] [--needs-me] --version <n>") with { SessionOk = true },
        Mission("PauseMission", typeof(PauseMissionRequest), "POST", "/sindri/missions/{id}/pause", "sindri mission pause <id> --version <n>") with { SessionOk = true },
        Mission("ResumeMission", typeof(ResumeMissionRequest), "POST", "/sindri/missions/{id}/resume", "sindri mission resume <id> --version <n>"),
        Mission("CancelMission", typeof(CancelMissionRequest), "POST", "/sindri/missions/{id}/cancel", "sindri mission cancel <id> --version <n>") with { Destructive = true },
        Mission("RetryMissionStage", typeof(RetryMissionStageRequest), "POST", "/sindri/missions/{id}/retry", "sindri mission retry <id> --stage <stage> --version <n>") with { SessionOk = true },
        Pending("FocusSession", ActionClass.Desk, "POST /sindri/sessions/{provider}/{id}/focus", "sindri agents focus <ref>", "CO-4a"),   // collector spec CA-4, CA-7: CO-4a binds its type
    ];

    // the mission writes (W26): served and refusing until it is built; approve, resume and cancel are the owner's
    private static CommandRow Mission(string action, Type request, string method, string route, string cli) =>
        new(ActionId.From(action), request, Variant: null, ActionClass.Desk, ServiceGrants: [], NeedsTerminal: false, SelfAudited: false,
            Destructive: false, ReadsViews: false, Shortcut: null, method, route, ShellRows.Form(cli), "pending:W26");

    /// <summary>A pending row: '&lt;Command&gt;[:&lt;variant&gt;]', its class, 'METHOD /route', its CLI form and the phase that ships it.</summary>
    private static CommandRow Pending(string action, ActionClass actionClass, string route, string cli, string phase)
    {
        var colon = action.IndexOf(':', StringComparison.Ordinal);
        var space = route.IndexOf(' ', StringComparison.Ordinal);
        return new CommandRow(ActionId.From(action), CommandType: null, colon < 0 ? null : action[(colon + 1)..], actionClass,
            ServiceGrants: [], NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            route[..space], route[(space + 1)..], ShellRows.Form(cli), "pending:" + phase);
    }
}
