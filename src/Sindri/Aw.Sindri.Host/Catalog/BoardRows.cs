using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.CreateBoard;

namespace Aw.Sindri.Host.Catalog;

/// <summary>
/// The boards' writes (issue 5044): make a board. Desk class like the item writes, but an agent session may run it too (SessionOk), as it may make a memory: a new board removes
/// and changes nothing. It reads the views (the name check), so it waits for them. The reads (list, show) are queries and have no row.
/// </summary>
internal static class BoardRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("CreateBoard"), typeof(CreateBoardRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/boards", ShellRows.Form("sindri board create <name> [--repo <repo>]"), "ready", SessionOk: true),
    ];
}
