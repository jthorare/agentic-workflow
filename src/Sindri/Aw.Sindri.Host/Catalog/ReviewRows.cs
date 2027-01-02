using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.LibraryRoots;
using Aw.Sindri.Features.ReadPullRequests;
using Aw.Sindri.Features.RecordReviewReceipt;
using Aw.Sindri.Features.RunReviewAction;
using Aw.Sindri.Features.SendReviewFix;
using Aw.Sindri.Features.SetReviewLogin;

namespace Aw.Sindri.Host.Catalog;

/// <summary>The PR review page's writes (spec §6.1, §9). Desk class like the item writes: a person or an agent session, except a comment on a pull request, which is the owner's press.</summary>
internal static class ReviewRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("SetReviewLogin"), typeof(SetReviewLoginRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/reviews/login", ShellRows.Form("sindri profile set <key> <value>"), "ready") { OwnerOnly = true },
        new(ActionId.From("ReadPullRequests"), typeof(ReadPullRequestsRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/reviews/repos", ShellRows.Form("sindri review read <repo>"), "ready"),
        new(ActionId.From("SendReviewFix"), typeof(SendReviewFixRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/reviews/{owner}/{repo}/{number}/fix", ShellRows.Form("sindri review fix <pr> <text>"), "ready"),
        new(ActionId.From("PostReviewFinding"), typeof(Features.PostReviewFinding.PostReviewFindingRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/reviews/{owner}/{repo}/{number}/comment", ShellRows.Form("sindri"), "ready") { OwnerOnly = true },
        new(ActionId.From("SubmitPullReview"), typeof(Features.SubmitPullReview.SubmitPullReviewRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/reviews/{owner}/{repo}/{number}/submit", ShellRows.Form("sindri"), "ready") { OwnerOnly = true },
        new(ActionId.From("RunReviewAction"), typeof(RunReviewActionRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/reviews/{owner}/{repo}/{number}/action", ShellRows.Form("sindri review action <pr> <command>"), "ready"),
        new(ActionId.From("RecordReviewReceipt"), typeof(RecordReviewReceiptRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/reviews/receipts", ShellRows.Form("sindri review receipt write <pr>"), "ready"),
        new(ActionId.From("AddLibraryRoot"), typeof(AddLibraryRootRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/library/roots", ShellRows.Form("sindri"), "ready", SessionOk: false) { OwnerOnly = true },
        new(ActionId.From("RemoveLibraryRoot"), typeof(RemoveLibraryRootRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "DELETE", "/sindri/library/roots/{name}", ShellRows.Form("sindri"), "ready", SessionOk: false) { OwnerOnly = true },
        new(ActionId.From("SetLibraryAw"), typeof(SetLibraryAwRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/library/aw", ShellRows.Form("sindri"), "ready", SessionOk: false) { OwnerOnly = true },
    ];
}
