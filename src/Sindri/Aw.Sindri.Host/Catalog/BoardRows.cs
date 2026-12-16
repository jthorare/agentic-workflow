using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.FocusRexSession;

namespace Aw.Sindri.Host.Catalog;

/// <summary>The boards' writes (boards spec D6): Open in Rex. Desk class, and the service refuses a caller that isn't the owner (SND-AUTH-002, OwnerCaller).</summary>
internal static class BoardRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("FocusRexSession"), typeof(FocusRexSessionRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/rex/focus", ShellRows.Form("sindri session focus-rex <block> [--json] [--no-start]"), "ready"),
    ];
}
