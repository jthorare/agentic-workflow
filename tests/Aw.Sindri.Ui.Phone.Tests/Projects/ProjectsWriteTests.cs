using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Phone.Tests.Projects;

[Lane(TestLane.Unit)]
public sealed class ProjectsWriteTests
{
    private const string Detach = "POST /sindri/projects/prj_2/detach";
    private const string Attach = "POST /sindri/projects";
    private const string OnCall = "POST /sindri/linear/triage/on-call";

    private readonly ProjectsRig _rig = new();

    [Fact]
    public void Notes_are_saved_without_a_fingerprint_and_with_the_version_that_was_read() => UiPump.Run(async () =>
    {
        var sheet = await _rig.Open("prj_1");
        await sheet.EditNotes.Run();
        Assert.Equal("old", sheet.Draft);
        sheet.Draft = "new";
        _rig.Sindri.On(ProjectsRig.Change, ProjectsRig.Accepted("prj_1"));
        await sheet.SaveNotes.Run();
        Assert.False(sheet.IsEditing);
        Assert.Equal("""{"version":1,"notes":"new"}""", _rig.Sindri.Sent[^1]);
        Assert.Empty(_rig.Owner.Asked);
    });

    [Fact]
    public void A_conflict_keeps_the_typed_notes_and_shows_the_newer_ones_before_a_second_save() => UiPump.Run(async () =>
    {
        var sheet = await _rig.Open("prj_1");
        await sheet.EditNotes.Run();
        sheet.Draft = "mine";
        _rig.Refuse(ProjectsRig.Change, "SND-PROJECT-409");
        _rig.Sindri.On(ProjectsRig.One, ProjectsRig.OneOf(ProjectsRig.Card("prj_1", "Export", notes: "theirs", version: 4)));
        await sheet.SaveNotes.Run();
        Assert.Equal(("mine", "theirs", true), (sheet.Draft, sheet.Newer, sheet.IsEditing));

        _rig.Sindri.On(ProjectsRig.Change, ProjectsRig.Accepted("prj_1"));
        await sheet.SaveNotes.Run();
        Assert.Equal("""{"version":4,"notes":"mine"}""", _rig.Sindri.Sent[^1]);
        Assert.False(sheet.IsEditing);
    });

    [Fact]
    public void A_save_whose_answer_was_lost_is_not_called_a_conflict_by_the_next_try() => UiPump.Run(async () =>
    {
        var sheet = await _rig.Open("prj_1");
        await sheet.EditNotes.Run();
        sheet.Draft = "mine";
        await sheet.SaveNotes.Run();
        Assert.Contains("Your text is still here.", sheet.NotesProblem, StringComparison.Ordinal);
        await _rig.Tab.Load();
        Assert.Equal("mine", _rig.Sheet.Draft);

        _rig.Refuse(ProjectsRig.Change, "SND-PROJECT-409");
        _rig.Sindri.On(ProjectsRig.One, ProjectsRig.OneOf(ProjectsRig.Card("prj_1", "Export", notes: "mine", version: 2)));
        await sheet.SaveNotes.Run();
        Assert.Equal((false, "Notes saved."), (sheet.IsEditing, sheet.Said));
    });

    [Fact]
    public void Back_asks_before_typed_notes_go_and_leaves_at_once_without_any() => UiPump.Run(async () =>
    {
        var sheet = await _rig.Open("prj_1");
        await sheet.EditNotes.Run();
        sheet.Draft = "typed";
        await _rig.Tab.Back.Run();
        Assert.True(_rig.Tab.Panes.IsPage && sheet.IsAskingDiscard);
        await sheet.KeepEditing.Run();
        Assert.Equal("typed", sheet.Draft);

        _rig.Tab.Panes.IsWide = true;
        _rig.Tab.Panes.IsWide = false;
        Assert.Equal("typed", _rig.Sheet.Draft);
        await _rig.Tab.Back.Run();
        await sheet.Discard.Run();
        Assert.False(_rig.Tab.Panes.IsPage || sheet.IsEditing);

        _rig.Tab.Panes.Pick("prj_1");
        await _rig.Tab.Back.Run();
        Assert.False(_rig.Tab.Panes.IsPage);
    });

    [Fact]
    public void Hide_asks_for_no_fingerprint_and_sends_the_version() => UiPump.Run(async () =>
    {
        _rig.Serve(ProjectsRig.Card("linear:project/1", "Export", origin: "led", version: 3));
        var sheet = await _rig.Open("linear:project/1");
        Assert.True(sheet.CanHide && !sheet.CanRemove);
        _rig.Sindri.On("POST /sindri/projects/hide", ProjectsRig.Accepted("linear:project/1"));
        await sheet.Hide.Run();
        Assert.Equal("""{"linear":"linear:project/1","hidden":true,"version":3}""", _rig.Sindri.Sent[^1]);
        Assert.Empty(_rig.Owner.Asked);
        Assert.Contains("Hidden", _rig.Tab.Said, StringComparison.Ordinal);
    });

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_removal_needs_the_owner_and_sends_nothing_without_one(bool available, bool passes) => UiPump.Run(async () =>
    {
        var sheet = await _rig.Open("prj_2");
        _rig.Sindri.On(Detach, ProjectsRig.Accepted("prj_2"));
        (_rig.Owner.IsAvailable, _rig.Owner.Passes) = (available, passes);
        await sheet.AskRemove.Run();
        Assert.Empty(_rig.Owner.Asked);
        await sheet.Remove.Run();
        Assert.Equal(0, _rig.Count(Detach));
        Assert.NotNull(sheet.Problem);

        (_rig.Owner.IsAvailable, _rig.Owner.Passes) = (true, true);
        _rig.Serve(ProjectsRig.Card("prj_1", "Export"));
        await sheet.Remove.Run();
        Assert.Equal(UnlockMethod.Biometrics, _rig.Owner.Asked[^1]);
        Assert.Contains("Touch ID", _rig.Owner.Reasons[^1], StringComparison.Ordinal);
        Assert.Equal(1, _rig.Count(Detach));
        Assert.Equal("Dark mode removed.", _rig.Tab.Gone);
    });

    [Fact]
    public void A_project_from_Linear_and_one_by_hand_both_need_the_owner() => UiPump.Run(async () =>
    {
        await _rig.Tab.Load();
        _rig.Sindri.On("GET /sindri/projects/linear", """{"error":null,"projects":[{"key":"linear:project/7","name":"Labels","lead":"Kim","state":"planned","openIssues":9,"url":null}]}""");
        _rig.Sindri.On(Attach, ProjectsRig.Accepted("prj_2"));
        await _rig.Tab.OpenAdd.Run();
        var add = _rig.Tab.Add!;
        await add.Load.Fresh();
        _rig.Owner.Passes = false;
        await Assert.Single(add.Choices).Attach.Run();
        Assert.Equal(0, _rig.Count(Attach));
        Assert.Same(add, _rig.Tab.Add);

        _rig.Owner.Passes = true;
        await add.Choices[0].Attach.Run();
        Assert.Equal("""{"linear":"linear:project/7"}""", _rig.Sindri.Sent[^1]);
        Assert.Null(_rig.Tab.Add);
        Assert.Equal("prj_2", _rig.Sheet.Id);

        await _rig.Tab.OpenAdd.Run();
        add = _rig.Tab.Add!;
        (add.Name, add.Target) = ("Move", "soon");
        Assert.False(_rig.Tab.CloseAdd());
        Assert.True(add.IsAskingDiscard && add.IsByHand);
        await add.AddByHand.Run();
        Assert.Equal(1, _rig.Count(Attach));
        add.Target = "2026-02-01";
        await add.AddByHand.Run();
        Assert.Equal("""{"name":"Move","target":"2026-02-01"}""", _rig.Sindri.Sent[^1]);
        Assert.Equal(3, _rig.Owner.Asked.Count);
    });

    [Fact]
    public void A_second_try_of_a_triage_action_has_the_same_id_and_another_action_its_own() => UiPump.Run(async () =>
    {
        const string act = "POST /sindri/linear/triage/AW-1/act";
        _rig.Sindri.On(ProjectsRig.Queue, ProjectsRig.QueueOf(connected: true, "AW-1"));
        await _rig.Tab.Load();
        _rig.Tab.Turn(ProjectView.Triage);
        var row = Assert.Single(_rig.Tab.Triage.Rows);
        await row.Accept.Run();
        Assert.NotNull(row.Problem);
        await _rig.Tab.Triage.Load();
        Assert.Same(row, Assert.Single(_rig.Tab.Triage.Rows));
        await row.Snooze.Run();
        _rig.Sindri.On(act, """{"outcome":"applied","key":"AW-1","action":"accept","clientId":"x","syncedToLinear":true,"runId":null,"workflowStatus":null,"message":"Accepted AW-1"}""");
        _rig.Sindri.On(ProjectsRig.Queue, ProjectsRig.QueueOf(connected: true));
        await row.Accept.Run();
        Assert.Equal(_rig.Sindri.Sent[0], _rig.Sindri.Sent[2]);
        Assert.NotEqual(Id(_rig.Sindri.Sent[0]), Id(_rig.Sindri.Sent[1]), StringComparer.Ordinal);
        Assert.True(Guid.TryParse(Id(_rig.Sindri.Sent[0]), out _));
        Assert.Equal("Accepted AW-1", _rig.Tab.Triage.Said);
        Assert.Equal("Triage queue is clear", _rig.Tab.Triage.Empty);

        static string Id(string body) => body.Split("\"clientId\":\"", StringSplitOptions.None)[1].Split('"')[0];
    });

    [Fact]
    public void Decline_asks_first_and_an_unread_queue_is_not_an_empty_one() => UiPump.Run(async () =>
    {
        _rig.Refuse(ProjectsRig.Queue, "SND-LINEAR-010", HttpStatusCode.ServiceUnavailable);
        await _rig.Tab.Load();
        _rig.Tab.Turn(ProjectView.Triage);
        Assert.NotNull(_rig.Tab.Triage.Problem);
        Assert.Null(_rig.Tab.Triage.Empty);
        _rig.Sindri.On(ProjectsRig.Queue, ProjectsRig.QueueOf(connected: false));
        await _rig.Tab.Triage.Retry.Fresh();
        Assert.Equal("Linear isn't connected", _rig.Tab.Triage.Empty);

        _rig.Sindri.On(ProjectsRig.Queue, ProjectsRig.QueueOf(connected: true, "AW-1"));
        await _rig.Tab.Triage.Load();
        var row = _rig.Tab.Triage.Rows[0];
        await row.AskDecline.Run();
        Assert.True(row.IsAskingDecline);
        Assert.Empty(_rig.Sindri.Sent);
        await row.Keep.Run();
        Assert.False(row.IsAskingDecline);
        Assert.Empty(_rig.Owner.Asked);
    });

    [Fact]
    public void Auto_triage_changes_only_after_the_owner_said_yes() => UiPump.Run(async () =>
    {
        await _rig.Tab.Load();
        var triage = _rig.Tab.Triage;
        _rig.Sindri.On(OnCall, $$"""{"onCall":{{ProjectsRig.OnCall(on: true)}},"changed":true,"baselined":true}""");
        _rig.Owner.Passes = false;
        await triage.SwitchOnCall.Run();
        Assert.Equal((0, false), (_rig.Count(OnCall), triage.IsOnCall));
        Assert.NotNull(triage.OnCallProblem);
        _rig.Owner.Passes = true;
        await triage.SwitchOnCall.Run();
        Assert.Equal("""{"enabled":true}""", _rig.Sindri.Sent[^1]);
        Assert.True(triage.IsOnCall);
    });
}
