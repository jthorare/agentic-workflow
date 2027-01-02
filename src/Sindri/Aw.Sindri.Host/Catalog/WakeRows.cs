using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.WakeCardAgent;

namespace Aw.Sindri.Host.Catalog;

/// <summary>The wake call and its take back (issue 6030). The seat read is a query and has no row. A session may ask for both; the service decides what its caller may do. Only a person brings back agents that ended together (issue 7063).</summary>
internal static class WakeRows
{
    private const string BringBackCli = "sindri board card wake --together [--json]";

    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        Row("WakeCardAgent", typeof(WakeCardAgentRequest), "/sindri/agents/wake", "sindri board card wake <card> [--text <text>] [--repo <repo>] [--request-id <uuid>] [--json]"),
        Row("CancelCardWake", typeof(CancelCardWakeRequest), "/sindri/agents/wake/cancel", "sindri board card wake --cancel <uuid> [--json]"),
        Row("BringAgentsBack", typeof(BringAgentsBackRequest), "/sindri/agents/bring-back", BringBackCli) with { SessionOk = false },
    ];

    private static CommandRow Row(string action, Type request, string route, string cli) =>
        new(ActionId.From(action), request, Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", route, ShellRows.Form(cli), "ready", SessionOk: true);
}
