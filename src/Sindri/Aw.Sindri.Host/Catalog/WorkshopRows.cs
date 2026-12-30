using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.ApproveWorkshop;
using Aw.Sindri.Features.WriteWorkshopDraft;

namespace Aw.Sindri.Host.Catalog;

/// <summary>The workshop's commands (issue 7047). Only the owner in person approves the steps that start a repo's app; the read is a query and has no row.</summary>
internal static class WorkshopRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("ApproveWorkshop"), typeof(ApproveWorkshopRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/workshop/approve", ShellRows.Form("sindri workshop approve <hash>"), "pending:Workshop", SessionOk: false) { OwnerOnly = true },
        new(ActionId.From("WriteWorkshopDraft"), typeof(WriteWorkshopDraftRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/workshop/draft/write", ShellRows.Form("sindri workshop draft <hash>"), "pending:Workshop", SessionOk: false) { OwnerOnly = true },
    ];
}
