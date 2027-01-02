using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.CancelJob;
using Aw.Sindri.Features.ExtraUsage;
using Aw.Sindri.Features.PauseService;
using Aw.Sindri.Features.PickSessionModel;
using Aw.Sindri.Features.RemoveSessionWorktree;
using Aw.Sindri.Features.ResumeJob;
using Aw.Sindri.Features.ResumeService;
using Aw.Sindri.Features.ReviveSession;
using Aw.Sindri.Features.RunService;
using Aw.Sindri.Features.StartSession;

namespace Aw.Sindri.Host.Catalog;

/// <summary>API P6's rows (API spec §3.2, §4.1, UI spec §7): running a service now and cancelling a job (job class), resuming a job parked for a model harness (desk class), pausing and resuming a service (desk class, a person or an agent session).</summary>
internal static class ServiceRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        JobRows.Job("RunService", typeof(RunServiceRequest), "/sindri/services/{name}/run", "sindri services run <name>"),
        new(ActionId.From("PauseService"), typeof(PauseServiceRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/services/{name}/pause", ShellRows.Form("sindri services pause <name>"), "ready"),
        new(ActionId.From("ResumeService"), typeof(ResumeServiceRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/services/{name}/resume", ShellRows.Form("sindri services resume <name>"), "ready"),
        new(ActionId.From("CancelJob"), typeof(CancelJobRequest), Variant: null, ActionClass.Job, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/jobs/{jobId}/cancel", ShellRows.Form("sindri jobs cancel <jobId>"), "ready"),
        new(ActionId.From("ReviveSession"), typeof(ReviveSessionRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/launches/{launchId}/revive", ShellRows.Form("sindri agents revive <launch>"), "ready"),
        new(ActionId.From("StartSession"), typeof(StartSessionRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/sessions",
            ShellRows.Form("sindri agents start --repo <r> --agent <a> [--model <id>] [--prompt <text>] [--worktree] [--act-id <id>]"),
            "ready"),   // agents spec §15.8: a person or an agent session
        new(ActionId.From("RemoveSessionWorktree"), typeof(RemoveSessionWorktreeRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: true, ReadsViews: false, Shortcut: null,
            "DELETE", "/sindri/sessions/{actId}/worktree", ShellRows.Form("sindri agents worktree remove <actId>"), "ready"),
        // why: owner-only on both, so an agent session can't put another agent in a step's place. The pick of an agent has no CLI verb:
        // the forms name the nearest ones, a switch to the other agent and the read that shows what waits
        new(ActionId.From("PickSessionModel"), typeof(PickSessionModelRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/sessions/{provider}/{id}/model-pick",
            ShellRows.Form("sindri wf switch <run> <node> [--item <index>]"), "ready") { OwnerOnly = true },
        new(ActionId.From("CancelModelPick"), typeof(CancelModelPickRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "DELETE", "/sindri/sessions/{provider}/{id}/model-pick",
            ShellRows.Form("sindri agents show <provider>/<id>"), "ready") { OwnerOnly = true },
        // why: owner-only, since an approval spends money. Nothing in the CLI answers it; the form names the read that shows the session
        new(ActionId.From("DecideExtraUsage"), typeof(DecideExtraUsageRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/quota/extra-usage-decision",
            ShellRows.Form("sindri agents show <provider>/<id>"), "ready") { OwnerOnly = true },
        new(ActionId.From("ResumeJob"), typeof(ResumeJobRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/jobs/{jobId}/resume", ShellRows.Form("sindri jobs resume <jobId>"), "ready"),
    ];
}
