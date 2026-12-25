using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.FocusSession;
using Aw.Sindri.Features.RecordLimitHit;
using Aw.Sindri.Features.SessionExit;
using Aw.Sindri.Features.SessionHeartbeat;
using Aw.Sindri.Features.StopSession;

namespace Aw.Sindri.Host.Catalog;

/// <summary>
/// API P10a's session rows (API spec §8.1, §4.1): 'session wrap''s heartbeat and exit calls. They are issue class (a session has its own launch secret) and carry no human token.
/// </summary>
internal static class SessionRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        Issue("SessionHeartbeat", typeof(SessionHeartbeatRequest), "/sindri/sessions/{launchId}/heartbeat"),
        Issue("SessionExit", typeof(SessionExitRequest), "/sindri/sessions/{launchId}/exit"),
        Issue("RecordLimitHit", typeof(RecordLimitHitRequest), "/sindri/launches/{launchId}/limit-hit"),
        Desk("FocusSession", typeof(FocusSessionRequest), "/sindri/sessions/{provider}/{id}/focus", "sindri agents focus <ref>"),
        Desk("StopSession", typeof(StopSessionRequest), "/sindri/sessions/{provider}/{id}/stop", "sindri agents stop <ref>", destructive: true),
    ];

    private static CommandRow Issue(string action, Type type, string route) =>
        new(ActionId.From(action), type, Variant: null, ActionClass.Issue, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", route, ShellRows.Form("sindri session wrap --launch <launchId>"), "ready");

    private static CommandRow Desk(string action, Type type, string route, string cli, bool destructive = false) =>
        new(ActionId.From(action), type, Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, destructive, ReadsViews: false, Shortcut: null,
            "POST", route, ShellRows.Form(cli), "ready")
        { OwnerOnly = true };
}
