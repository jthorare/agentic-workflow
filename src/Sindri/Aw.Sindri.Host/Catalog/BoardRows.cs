using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.BindAgent;
using Aw.Sindri.Features.FocusRexSession;

namespace Aw.Sindri.Host.Catalog;

/// <summary>The boards' writes (boards spec D6): Open in Rex (Desk class; the service refuses a caller that isn't the owner, SND-AUTH-002, OwnerCaller) and agent_bind (Desk class with SessionOk: a session binds itself, and only itself).</summary>
internal static class BoardRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("FocusRexSession"), typeof(FocusRexSessionRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/rex/focus", ShellRows.Form("sindri session focus-rex <block> [--json] [--no-start]"), "ready"),
        new(ActionId.From("BindAgent"), typeof(BindAgentRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/agents/bind", ShellRows.Form("sindri session bind [--issue <key>] [--pr <owner/name#n>] [--card <id>] [--rex-block <id>] [--json] [--no-start]"), "ready", SessionOk: true),
    ];
}
