using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.BindAgent;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.FocusRexSession;

namespace Aw.Sindri.Host.Catalog;

/// <summary>
/// The boards' writes. Make a board (issue 5044): Desk class like the item writes, but an agent session may run it too (SessionOk), as it may make a memory: a new board removes
/// and changes nothing. It reads the views (the name check), so it waits for them. The reads (list, show) are queries and have no row. Open in Rex (boards spec D6; Desk class;
/// the service refuses a caller that isn't the owner, SND-AUTH-002, OwnerCaller) and agent_bind (Desk class with SessionOk: a session binds itself, and only itself).
/// </summary>
internal static class BoardRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("CreateBoard"), typeof(CreateBoardRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/boards", ShellRows.Form("sindri board create <name> [--repo <repo>]"), "ready", SessionOk: true),
        new(ActionId.From("FocusRexSession"), typeof(FocusRexSessionRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/rex/focus", ShellRows.Form("sindri session focus-rex <block> [--json] [--no-start]"), "ready"),
        new(ActionId.From("BindAgent"), typeof(BindAgentRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/agents/bind", ShellRows.Form("sindri session bind [--issue <key>] [--pr <pr>] [--card <id>] [--rex-block <id>] [--json] [--no-start]"), "ready", SessionOk: true),
        new(ActionId.From("SyncRexWall"), typeof(SyncRexWallRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/boards/{board}/wall", ShellRows.Form("sindri board wall <board> [--rebuild] [--json] [--no-start]"), "ready"),
    ];
}
