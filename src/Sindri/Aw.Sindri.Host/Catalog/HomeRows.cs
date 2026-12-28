using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.HomeDecisions;

namespace Aw.Sindri.Host.Catalog;

/// <summary>
/// The Home writes (home spec §8): the act on a decision (issue 5251). A person, a paired device or an agent session may run it, but a paired device can't answer an aw-meta lane question; the closest CLI form is 'sindri answer'.
/// It reads the views (the versions the owner saw are checked against them), so it waits for them.
/// </summary>
internal static class HomeRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("ActOnDecision"), typeof(ActOnDecisionRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/home/rows/{id}/act", ShellRows.Form("sindri answer <question> [--text <text>] [--choice <choice>] [--item <index>]"), "pending:HomeAnswer"),
    ];
}
