using System.Net;
using System.Text.Json.Nodes;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Linear;
using Aw.Sindri.Ui.Views.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>
/// The issue sheet as drawn when the owner may write: a write that lands leaves focus where the owner is typing, and Linear's names are plain text in the pickers, the labels
/// and the project.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class LinearIssueSheetViewTests : FrameHost
{
    // Made on first use, inside the UI session: the sheet's view model belongs to the thread that builds it.
    private readonly Lazy<ThreadedCommentFixture> _fixture = new(() => new ThreadedCommentFixture());

    private ThreadedCommentFixture F => _fixture.Value;

    // The writable ENG-12 alone in a window.
    private async Task Shown(Func<Window, LinearIssueSheetViewModel, Task> body)
    {
        _ = await F.Opened(Token);
        var window = new Window { Width = 520, Height = 900, Content = new LinearIssueSheetView { DataContext = F.Edit.Sheet } };
        window.Show();
        try
        {
            Settle(window);
            await body(window, F.Edit.Sheet);
        }
        finally
        {
            window.Close();
        }
    }

    private static TextBox ReplyBox(Window window, CommentThreadViewModel thread) =>
        window.GetVisualDescendants().OfType<TextBox>().First(c => c.Name == "ThreadReplyBox" && ReferenceEquals(c.DataContext, thread));

    // Opens the reply box under Sam's comment and waits until it has focus.
    private async Task<CommentThreadViewModel> Replying(Window window)
    {
        var thread = F.Thread(ThreadedCommentFixture.Sam);
        thread.StartReply();
        await Until(window, () => ReplyBox(window, thread).IsFocused, "the reply box never took focus");
        return thread;
    }

    private static TaskCompletionSource Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static T Field<T>(Window window, string name, string label)
        where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name && c.IsEffectivelyVisible && c.DataContext is LinearEditFieldViewModel field && field.Label == label);

    private static List<string?> Drawn(Control control) => [.. control.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)];

    private static List<string> Offered(ComboBox picker) => [.. picker.Items.OfType<LinearChoiceViewModel>().Select(c => c.Name)];

    // The team's lookups with a control character or a bidi mark in one name of each kind.
    private static RouteAnswer RawLookups()
    {
        var lookups = JsonNode.Parse(GoldenFiles.Api("linear-lookups", "eng"))!;
        lookups["states"]![4]!["name"] = "Do\u202Ene";
        lookups["members"]![1]!["name"] = "Sam\u202E Lee";
        lookups["cycles"]![1]!["name"] = "Cycle\u0007 15";
        lookups["labels"]![0]!["name"] = "bu\u202Eg";
        return new(HttpStatusCode.OK, lookups.ToJsonString());
    }

    // ENG-12 with values of its own that the lookups don't hold, so each picker adds the issue's own name.
    private void ServeRawNames()
    {
        F.Edit.Server.LinearLookupsAnswer = RawLookups();
        F.Issue["state"] = new JsonObject { ["id"] = "00000000-0000-4000-8000-000000000059", ["name"] = "Bloc\u202Eked", ["type"] = "started" };
        F.Issue["assignee"] = new JsonObject { ["id"] = "00000000-0000-4000-8000-0000000000a9", ["name"] = "Kim\u2066 Roe" };
        F.Issue["cycle"] = new JsonObject { ["id"] = "00000000-0000-4000-8000-0000000000c9", ["number"] = 13, ["name"] = "Cycle\u0007 13" };
        F.Issue["labels"]!.AsArray().Add(new JsonObject { ["id"] = "00000000-0000-4000-8000-0000000000d9", ["name"] = "needs_\u202Ereview", ["color"] = "#5e6ad2" });
        F.Issue["project"]!["name"] = "Sync\u001B[31m worker";
        F.Serve();
    }

    [Fact]
    public Task A_posted_comment_leaves_focus_in_the_reply_box_the_owner_moved_to() => OnUi(() => Shown(async (window, sheet) =>
    {
        var gate = F.Edit.Server.LinearCommentGate = Gate();
        sheet.CommentText = "Budget resets at midnight UTC: agreed.";
        var posting = sheet.Post(Token);
        var thread = await Replying(window);

        gate.SetResult();
        await posting;
        Settle(window);

        Assert.Equal("Posted", sheet.CommentStatus);
        Assert.False(Named<TextBox>(window, "IssueCommentBox").IsFocused, "the posted comment pulled focus into the comment box");
        Assert.True(ReplyBox(window, thread).IsFocused, "the reply box lost focus");
    }));

    [Fact]
    public Task An_applied_save_leaves_focus_in_the_reply_box_the_owner_moved_to() => OnUi(() => Shown(async (window, sheet) =>
    {
        var gate = F.Edit.Server.LinearChangeGate = Gate();
        F.Edit.Pick("Priority", "High");
        var saving = sheet.Save(Token);
        var thread = await Replying(window);

        gate.SetResult();
        await saving;
        Settle(window);

        Assert.StartsWith("Saved.", sheet.StatusLine, StringComparison.Ordinal);
        Assert.False(Named<TextBox>(window, "IssueTitleBox").IsFocused, "the applied save pulled focus into the title");
        Assert.True(ReplyBox(window, thread).IsFocused, "the reply box lost focus");
    }));

    // Posting disables the box that had focus, so by the time the answer lands focus may be nowhere: it still comes back.
    [Fact]
    public Task A_posted_comment_gives_focus_back_to_the_comment_box_it_was_typed_in() => OnUi(() => Shown(async (window, sheet) =>
    {
        var box = Named<TextBox>(window, "IssueCommentBox");
        sheet.CommentText = "Budget resets at midnight UTC: agreed.";
        _ = box.Focus();
        await Until(window, () => box.IsFocused, "the comment box never took focus");

        await sheet.Post(Token);

        await Until(window, () => box.IsFocused, "focus never came back to the comment box");
    }));

    [Fact]
    public Task An_applied_save_gives_focus_to_the_title_when_it_was_asked_from_the_form() => OnUi(() => Shown(async (window, sheet) =>
    {
        F.Edit.Pick("Priority", "High");
        var save = Named<Button>(window, "IssueSave");
        await Until(window, () => save.IsEffectivelyEnabled, "Save never turned on");
        _ = save.Focus();
        await Until(window, () => save.IsFocused, "Save never took focus");

        await sheet.Save(Token);

        await Until(window, () => Named<TextBox>(window, "IssueTitleBox").IsFocused, "focus never went to the title");
    }));

    [Fact]
    public Task Keep_editing_always_gives_focus_to_the_title() => OnUi(() => Shown(async (window, sheet) =>
    {
        _ = await Replying(window);
        F.Thread(ThreadedCommentFixture.Sam).ReplyText = "Then we agree.";
        Assert.True(sheet.Leaving());
        await Until(window, () => Named<Button>(window, "IssueKeepEditing").IsFocused, "the question never took focus");

        sheet.KeepEditing();

        await Until(window, () => Named<TextBox>(window, "IssueTitleBox").IsFocused, "focus never went to the title");
    }));

    [Fact]
    public Task The_pickers_offer_and_show_linears_names_without_controls_or_bidi_marks() => OnUi(() =>
    {
        ServeRawNames();
        return Shown((window, sheet) =>
        {
            var (state, assignee, cycle) = (Field<ComboBox>(window, "IssueFieldPicker", "State"), Field<ComboBox>(window, "IssueFieldPicker", "Assignee"), Field<ComboBox>(window, "IssueFieldPicker", "Cycle"));

            Assert.True(sheet.CanEdit);
            Assert.Equal(["Backlog", "Todo", "In Progress", "In Review", "Done", "Blocked"], Offered(state), StringComparer.Ordinal);
            Assert.Equal(["Unassigned", "Joi Example", "Sam Lee", "Kim Roe"], Offered(assignee), StringComparer.Ordinal);
            Assert.Equal(["No cycle", "Cycle 14", "Cycle 15", "Cycle 13"], Offered(cycle), StringComparer.Ordinal);
            Assert.Equal(("State: Blocked", "Assignee: Kim Roe", "Cycle: Cycle 13"), (AutomationProperties.GetName(state), AutomationProperties.GetName(assignee), AutomationProperties.GetName(cycle)));
            Assert.Contains("Blocked", Drawn(state), StringComparer.Ordinal);
            return Task.CompletedTask;
        });
    });

    [Fact]
    public Task The_labels_and_the_project_are_shown_without_controls_or_bidi_marks() => OnUi(() =>
    {
        ServeRawNames();
        return Shown((window, _) =>
        {
            var boxes = Field<ItemsControl>(window, "IssueFieldTicks", "Labels").GetVisualDescendants().OfType<CheckBox>().ToList();
            var project = Field<Border>(window, "IssueFieldFixed", "Project");

            Assert.Equal(["bug", "api", "needs_review"], boxes.Select(AutomationProperties.GetName), StringComparer.Ordinal);
            Assert.Equal(["bug", "api", "needs_review"], boxes.SelectMany(Drawn), StringComparer.Ordinal);
            Assert.Equal("Project: Sync worker", AutomationProperties.GetName(project));
            Assert.Equal(["Sync worker"], Drawn(project), StringComparer.Ordinal);
            return Task.CompletedTask;
        });
    });

    // A CheckBox reads the underscore of string content as an access key: "needs_review" would show as "needsreview".
    [Fact]
    public Task A_labels_underscore_is_text_and_not_an_access_key() => OnUi(() =>
    {
        F.Issue["labels"]!.AsArray().Add(new JsonObject { ["id"] = "00000000-0000-4000-8000-0000000000d9", ["name"] = "needs_review", ["color"] = "#5e6ad2" });
        F.Serve();
        return Shown((window, _) =>
        {
            var box = Field<ItemsControl>(window, "IssueFieldTicks", "Labels").GetVisualDescendants().OfType<CheckBox>().Single(b => AutomationProperties.GetName(b) == "needs_review");

            Assert.Empty(box.GetVisualDescendants().OfType<AccessText>());
            Assert.Equal(["needs_review"], Drawn(box), StringComparer.Ordinal);
            return Task.CompletedTask;
        });
    });

    [Fact]
    public Task A_refused_read_shows_its_reason_and_Retry_reads_the_issue_again() => OnUi(() =>
    {
        F.Edit.Server.LinearIssueAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-VIEW-001", "views stalled at event 100");
        return Shown(async (window, sheet) =>
        {
            var problem = Named<Border>(window, "IssueProblemText");
            var retry = Named<Button>(window, "IssueReadRetry");
            var openInLinear = Named<Button>(window, "IssueOpenInLinear");

            Assert.Equal("Views stalled at event 100 · SND-VIEW-001", AutomationProperties.GetName(problem));
            Assert.True(retry.IsEffectivelyVisible);
            Assert.False(openInLinear.IsEffectivelyVisible);

            F.Serve();
            retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            await Until(window, () => sheet.IsShown && Named<Control>(window, "IssueBody").IsEffectivelyVisible, "Retry never drew the issue");
            Assert.False(Named<Control>(window, "IssueProblem").IsEffectivelyVisible);
        });
    });
}
