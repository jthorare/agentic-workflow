using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.KeepAttachment;

namespace Aw.Sindri.Host.Catalog;

/// <summary>Giving an agent a file (issue 6083): the owner pastes or drops it into a terminal of the app, so the CLI form is the bare command that opens it.</summary>
internal static class AttachmentRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("KeepAttachment"), typeof(KeepAttachmentRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/attachments", ShellRows.Form("sindri"), "ready", SessionOk: false) { OwnerOnly = true },
    ];
}
