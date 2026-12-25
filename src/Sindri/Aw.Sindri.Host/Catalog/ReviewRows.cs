using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.RecordReviewReceipt;
using Aw.Sindri.Features.RerunReviewChecks;
using Aw.Sindri.Features.RunReviewAction;
using Aw.Sindri.Features.SendReview;
using Aw.Sindri.Features.SendReviewFix;
using Aw.Sindri.Features.SetReviewLogin;

namespace Aw.Sindri.Host.Catalog;

/// <summary>The PR review page's writes (spec §6.1, §9). Desk class like the item writes: a person or an agent session.</summary>
internal static class ReviewRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("SetReviewLogin"), typeof(SetReviewLoginRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/reviews/login", ShellRows.Form("sindri profile set <key> <value>"), "ready"),
        new(ActionId.From("SendReview"), typeof(SendReviewRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/reviews/{owner}/{repo}/{number}/review", ShellRows.Form("sindri review send <pr>"), "ready"),
        new(ActionId.From("RerunReviewChecks"), typeof(RerunReviewChecksRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/reviews/{owner}/{repo}/{number}/rerun", ShellRows.Form("sindri review rerun <pr>"), "ready"),
        new(ActionId.From("SendReviewFix"), typeof(SendReviewFixRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/reviews/{owner}/{repo}/{number}/fix", ShellRows.Form("sindri review fix <pr> <text>"), "ready"),
        new(ActionId.From("RunReviewAction"), typeof(RunReviewActionRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/reviews/{owner}/{repo}/{number}/action", ShellRows.Form("sindri review action <pr> <command>"), "ready"),
        new(ActionId.From("RecordReviewReceipt"), typeof(RecordReviewReceiptRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/reviews/receipts", ShellRows.Form("sindri review receipt write <pr>"), "ready"),
    ];
}
