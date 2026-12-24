using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.AgentNodeControl;
using Aw.Sindri.Features.AnswerQuestion;
using Aw.Sindri.Features.ArmWorkflowTimer;
using Aw.Sindri.Features.CancelWorkflowRun;
using Aw.Sindri.Features.MarkWorkflowRunSeen;
using Aw.Sindri.Features.RerunWorkflowRun;
using Aw.Sindri.Features.RunWorkflow;
using Aw.Sindri.Features.WorkflowResume;

namespace Aw.Sindri.Host.Catalog;

/// <summary>The graph run commands (issue 2258, PR 6): starting a run of a workflow's active revision (or one saved revision once, #3691) by hand and cancelling a run (an agent session may run both: Part 1, every verb for agents), and taking over and handing back the 'run_agent' node a run waits on (#2472). Desk class, open to agent sessions too.</summary>
internal static class WorkflowRunRows
{
    internal static IReadOnlyList<CommandRow> All { get; } =
    [
        new(ActionId.From("RunWorkflow"), typeof(RunWorkflowRequest), Variant: null, ActionClass.Desk, ServiceGrants: ["setup"],   // first-run spec decision 19: the setup service runs hello-sindri once
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/workflows/{slug}/runs", ShellRows.Form("sindri wf run <slug> [--revision <n>] [--payload <json>]"), "ready", SessionOk: true),
        new(ActionId.From("CancelWorkflowRun"), typeof(CancelWorkflowRunRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/workflow-runs/{run}/cancel", ShellRows.Form("sindri wf cancel <run>"), "ready", SessionOk: true),
        new(ActionId.From("ArmWorkflowTimer"), typeof(ArmWorkflowTimerRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/workflow-runs/{run}/timers", ShellRows.Form("sindri wf timer <run> --note <text> --key <key> [--in <delay>] [--at <time>] [--node <node>] [--item <index>]"), "ready", SessionOk: true),
        new(ActionId.From("RerunWorkflowRun"), typeof(RerunWorkflowRunRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/workflow-runs/{run}/rerun", ShellRows.Form("sindri wf rerun <run> --from <node> [--input <json>] [--continue]"), "ready", SessionOk: true),
        new(ActionId.From("MarkWorkflowRunSeen"), typeof(MarkWorkflowRunSeenRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/workflow-runs/{run}/seen", ShellRows.Form("sindri wf seen <run>"), "ready"),
        new(ActionId.From("ClearNotices"), typeof(ClearNoticesRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/needs-you/notices/clear", ShellRows.Form("sindri wf clear-notes"), "ready"),
        new(ActionId.From("AnswerQuestion"), typeof(AnswerQuestionRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/workflow-runs/{run}/nodes/{node}/answer", ShellRows.Form("sindri answer <question> [--text <text>] [--choice <choice>] [--item <index>]"), "ready", SessionOk: true),
        new(ActionId.From("ResumeWorkflow"), typeof(ResumeWorkflowRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: true, Shortcut: null,
            "POST", "/sindri/workflow-runs/{run}/nodes/{node}/resume", ShellRows.Form("sindri answer <question> [--text <text>] [--choice <choice>] [--item <index>]"), "ready"),
        new(ActionId.From("TakeOverAgentNode"), typeof(TakeOverAgentNodeRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/workflow-runs/{run}/nodes/{node}/takeover", ShellRows.Form("sindri wf takeover <run> <node> [--item <index>]"), "ready"),
        new(ActionId.From("HandBackAgentNode"), typeof(HandBackAgentNodeRequest), Variant: null, ActionClass.Desk, ServiceGrants: [],
            NeedsTerminal: false, SelfAudited: false, Destructive: false, ReadsViews: false, Shortcut: null,
            "POST", "/sindri/workflow-runs/{run}/nodes/{node}/handback", ShellRows.Form("sindri wf handback <run> <node> [--item <index>]"), "ready"),
    ];
}
