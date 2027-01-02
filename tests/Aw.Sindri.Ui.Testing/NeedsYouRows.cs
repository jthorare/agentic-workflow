using System.Globalization;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.ViewModels.NeedsYou;

namespace Aw.Sindri.Ui.Testing;

/// <summary>Builders for needs-you rows in the shapes the screens fixture gives (a park, a decision, a failure, a profile drift).</summary>
internal static class NeedsYouRows
{
    internal const string ProfileHash = "932d876195e0684a7eef2cfb155d03297bc90219dd98257fb87549114040c79a";

    internal const string Command = "sindri workflow answer ITM-01JC8 --grant 1";

    internal const string DeskInstance = "WFI-44393da815f188cea9c6fe30ae2a30a6";

    /// <summary>An open desk task (a person's approval): the engine's CompleteStep, ready, and the instance it reports on.</summary>
    internal static NeedsYouEntry Desk(string instance = DeskInstance) => new("desk:" + instance, NeedsYouUrgency.Colour)
    {
        Kind = "park",
        Chip = new StateChip("DESK TASK", ChipTone.Attn),
        ShownId = "ITM-01JL1",
        Title = "Try the engine",
        Repo = "demo",
        Label = "desk task",
        Reason = "a desk task is open (ITM-01JL1/dev-desk-round-trip/1)",
        Since = A.Noon.AddMinutes(-26),
        PrimaryAction = "CompleteStep",
        Actions = [new NeedsYouAction("CompleteStep", "Complete", ActionReadiness.Ready, "sindri workflow complete ITM-01JL1/dev-desk-round-trip/1 --run <run> --outcome <outcome>", RejectLike: false)],
        Subject = new NeedsYouSubject("instance", instance),
        ItemId = "ITM-01JL1",
        Cli = "sindri workflow complete ITM-01JL1/dev-desk-round-trip/1 --run <run> --outcome <outcome>",
        Open = new NeedsYouOpenView("workflow/ITM-01JL1/dev-desk-round-trip/1", "Answer the question"),
    };

    /// <summary>A paused run whose rounds are used up: "Grant rounds" is protected, so the app shows its command.</summary>
    internal static NeedsYouEntry Grant(string id = "park:WFI-1") => Park(id) with
    {
        PrimaryAction = "ApplyCommand:answer-grant",
        Actions = [new NeedsYouAction("ApplyCommand:answer-grant", "Grant rounds", ActionReadiness.Ready, "sindri workflow answer ITM-01JC8/step/1 --grant 1", RejectLike: false)],
        Cli = "sindri workflow answer ITM-01JC8/step/1 --grant 1",
    };

    /// <summary>A parked item: a protected primary and its command.</summary>
    internal static NeedsYouEntry Park(string id = "park:ITM-01JC8", int minutes = 12) => new(id, NeedsYouUrgency.Pulse)
    {
        Kind = "park",
        Chip = new StateChip("PARKED", ChipTone.Attn),
        ShownId = "ITM-01JC8",
        Title = "Retry storm in outbox dispatcher",
        Repo = "agentic-workflow",
        Label = "checks failed twice with the same findings",
        Reason = "checks failed twice with the same findings",
        Since = A.Noon.AddMinutes(-minutes),
        PrimaryAction = "GrantRounds",
        Actions = [new NeedsYouAction("GrantRounds", "Grant rounds", ActionReadiness.Ready, Command, RejectLike: false)],
        Subject = new NeedsYouSubject("item", "ITM-01JC8"),
        ItemId = "ITM-01JC8",
        Cli = Command,
    };

    /// <summary>A decision: Accept (recommended, first) and Decline (rejectLike).</summary>
    internal static NeedsYouEntry Decision(string id = "decision:DEC-1", string? item = "ITM-01JD2") => new(id, NeedsYouUrgency.Pulse)
    {
        Kind = "decision",
        Chip = new StateChip("DECISION", ChipTone.Attn),
        ShownId = "REQ-01JD4",
        Title = "Re-scope: drop the iOS head from this item",
        Repo = "sindri-app",
        Label = "decision · re-scope",
        FiledBy = "session:cli",
        Reason = "re-scope request from session:cli",
        Since = A.Noon.AddMinutes(-26),
        PrimaryAction = "Decide",
        Actions =
        [
            new NeedsYouAction("Decide", "Accept", ActionReadiness.Ready, "sindri decide DEC-1 accept", RejectLike: false) { OptionId = "accept", Recommended = true },
            new NeedsYouAction("Decide", "Decline", ActionReadiness.Ready, "sindri decide DEC-1 decline", RejectLike: true) { OptionId = "decline" },
        ],
        Subject = new NeedsYouSubject("decision", "DEC-1"),
        ItemId = item,
        Cli = "sindri decide DEC-1 <choice>",
    };

    /// <summary>A failed service: RunService and PauseService are not available yet.</summary>
    internal static NeedsYouEntry Failure(string id = "failure:service:index") => new(id, NeedsYouUrgency.Colour)
    {
        Kind = "failure",
        Chip = new StateChip("FAILED", ChipTone.Fail),
        Title = "Nightly index build",
        Label = "failure · index",
        Reason = "SND-SCHED-001: A background service failed",
        Since = A.Noon.AddHours(-9),
        PrimaryAction = "RunService",
        Actions =
        [
            new NeedsYouAction("RunService", "Run again", ActionReadiness.Pending, "sindri services run index", RejectLike: false),
            new NeedsYouAction("PauseService", "Pause", ActionReadiness.Pending, "sindri services pause index", RejectLike: false),
        ],
        Subject = new NeedsYouSubject("service", "index"),
        Cli = "sindri services run index",
    };

    /// <summary>A workflow's note (issue 5368): its one action dismisses it, and its open target names the run.</summary>
    internal static NeedsYouEntry Note(string run = "nightly@3:12") => new("workflow-notify:" + run + ":notify", NeedsYouUrgency.Pulse)
    {
        Kind = "workflow-notify",
        Chip = new StateChip("WORKFLOW-NOTIFY", ChipTone.Attn),
        Title = "Daily digest",
        Label = "workflow · note",
        Reason = "3 pull requests merged",
        Since = A.Noon.AddHours(-1),
        PrimaryAction = "MarkWorkflowRunSeen",
        Actions = [new NeedsYouAction("MarkWorkflowRunSeen", "Dismiss", ActionReadiness.Ready, "sindri wf seen " + run, RejectLike: false)],
        Subject = new NeedsYouSubject("workflow-run", run.Replace('@', '.')),
        Cli = "sindri wf seen " + run,
        Open = new NeedsYouOpenView("workflow-run/" + run, "Open the run"),
    };

    /// <summary>A calm settings row (a generic fixture row the list tests share; the server no longer sends a profile approval): the subject optional.</summary>
    internal static NeedsYouEntry Profile(NeedsYouSubject? subject = null) => new("profile:drift", NeedsYouUrgency.Calm)
    {
        Kind = "profile",
        Chip = new StateChip("PROFILE", ChipTone.Attn),
        Title = "Profile changed since approval · 2 keys",
        Label = "profile · drifted",
        Reason = "1 key path changed: services.scorer.every",
        Since = A.Noon.AddHours(-2),
        PrimaryAction = "ApproveProfile",
        Actions = [new NeedsYouAction("ApproveProfile", "Approve", ActionReadiness.Ready, "sindri profile approve 3f1c09", RejectLike: false)],
        Subject = subject,
        Cli = "sindri profile approve 3f1c09",
    };

    /// <summary>The setup row that waits on approve-all: its primary is ApproveAllRecipes.</summary>
    internal static NeedsYouEntry SetupRecipes(ActionReadiness readiness = ActionReadiness.Ready) => new("setup:recipes", NeedsYouUrgency.Calm)
    {
        Kind = "setup",
        Chip = new StateChip("SETUP", ChipTone.Attn),
        Title = "2 new workflows to approve",
        Label = "setup · workflows",
        Reason = "2 workflows are new or changed",
        Since = A.Noon.AddHours(-1),
        PrimaryAction = "ApproveAllRecipes",
        Actions = [new NeedsYouAction("ApproveAllRecipes", "Approve all", readiness, "sindri recipe approve-all", RejectLike: false)],
        Cli = "sindri recipe approve-all",
    };

    /// <summary>A changed workflow: its single approve is a later slice's, so the bar shows the command only.</summary>
    internal static NeedsYouEntry Recipe(string id = "workflow.step") => new("recipe:" + id, NeedsYouUrgency.Calm)
    {
        Kind = "recipe",
        Chip = new StateChip("RECIPE", ChipTone.Attn),
        Title = "One step changed",
        Label = "workflow · changed",
        Reason = "the recipe changed since it was approved",
        Since = A.Noon.AddHours(-1),
        PrimaryAction = "ApproveRecipe",
        Actions = [new NeedsYouAction("ApproveRecipe", "Approve", ActionReadiness.Ready, "sindri recipe approve " + id, RejectLike: false)],
        Subject = new NeedsYouSubject("recipe", id),
        Cli = "sindri recipe approve " + id,
    };

    /// <summary>A run that failed, as Sindri serves it: in colour, never "new".</summary>
    internal static NeedsYouEntry FailedRun(string run) => Failure("run-failed:" + run) with
    {
        Kind = NeedsYouKinds.RunFailed,
        Title = "Run of nightly failed",
        Label = "workflow · run failed",
        Reason = "a step ended with failed",
        PrimaryAction = "",
        Actions = [],
        Subject = new NeedsYouSubject("workflow-run", run.Replace('@', '.')),
        Cli = "sindri wf run-show " + run,
        Open = new NeedsYouOpenView("workflow-run/" + run, "Open the run"),
    };

    /// <summary>A pulse row with just an id, for lists that need many.</summary>
    internal static NeedsYouEntry Many(int n)
    {
        var shown = string.Create(CultureInfo.InvariantCulture, $"ITM-{n:D5}");
        return Park("park:" + shown) with { ShownId = shown };
    }
}
