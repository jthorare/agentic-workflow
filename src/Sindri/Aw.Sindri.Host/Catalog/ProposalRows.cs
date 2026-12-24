using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.InboxTriage;
using Aw.Sindri.Features.RejectProposal;
using Aw.Sindri.Features.ReleaseProposal;

namespace Aw.Sindri.Host.Catalog;

/// <summary>
/// Proposals (issue 3787, piece 3): reject and release are the owner's desk commands, refused to an agent session so no agent decides which of its own proposals live.
/// The reads (list, show) are queries and have no row.
/// </summary>
internal static class ProposalRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("RejectProposal"), typeof(RejectProposalRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/proposals/{id}/reject", ShellRows.Form("sindri proposal reject <id>"), "ready", SessionOk: false),
        new(ActionId.From("ReleaseProposal"), typeof(ReleaseProposalRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/proposals/{id}/release", ShellRows.Form("sindri proposal release <id>"), "ready", SessionOk: false),
        new(ActionId.From("ReopenTriage"), typeof(ReopenTriageRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/triage/{key}/reopen", ShellRows.Form("sindri triage reopen <key>"), "ready", SessionOk: false),   // the owner's (OwnerCaller): an agent session gets SND-AUTH-002
    ];
}
