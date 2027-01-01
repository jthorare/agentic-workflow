using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Reviews;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Reviews;

/// <summary>What the phone sends about a pull request: for which commit, after which check, and what stays when it fails.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewWriteTests
{
    private const string CardMerge = "GET /sindri/board-cards/crd_1/merge";

    private readonly ReviewsRig _rig = new();

    [Fact]
    public void A_review_names_the_commit_that_was_on_the_screen_when_it_was_tapped() => UiPump.Run(async () =>
    {
        _rig.Sindri.On(ReviewsRig.Submit, """{"already":false}""");
        var sheet = await _rig.Write(ReviewVerdict.Approve, "Good");
        _rig.Owner.Waits = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var sending = sheet.Submit.Run();

        // While the phone asks, a push arrives, the page is read again and the form changes.
        _rig.Sindri.On(ReviewsRig.One, ReviewsRig.PageOf(1, ReviewsRig.New));
        await _rig.Pull.Load();
        sheet.Choose(ReviewVerdict.RequestChanges);
        sheet.Body = "Bad";
        Assert.Equal(0, _rig.Count(ReviewsRig.Submit));
        _rig.Owner.Waits.SetResult(true);
        await sending;

        var sent = JsonElement.Parse(_rig.Sindri.Sent.Single());
        Assert.Equal((ReviewsRig.Old, "approve", "Good"), (sent.GetProperty("expectedHead").GetString(), sent.GetProperty("verdict").GetString(), sent.GetProperty("body").GetString()));
        Assert.Equal("Confirm with Touch ID — Approve (acme/shop#1 at aaaaaaa)", _rig.Owner.Reasons.Single());
        Assert.Null(_rig.Tab.Sheet);
        Assert.Equal("You approved acme/shop#1.", _rig.Pull.Said);
    });

    [Theory]
    [InlineData(true, "Not confirmed. Nothing was sent.")]
    [InlineData(false, "Set a device passcode in Settings to confirm this action.")]
    public void Nothing_is_sent_without_the_owners_yes(bool hasCheck, string why) => UiPump.Run(async () =>
    {
        (_rig.Owner.IsAvailable, _rig.Owner.Passes) = (hasCheck, false);
        var sheet = await _rig.Write(ReviewVerdict.RequestChanges, "Stop");
        await sheet.Submit.Run();
        Assert.Equal(why, sheet.Problem);
        Assert.Empty(_rig.Sindri.Sent);
        Assert.Equal("Stop", sheet.Body);
    });

    [Fact]
    public void New_commits_keep_the_text_and_hold_the_send_until_the_person_looked() => UiPump.Run(async () =>
    {
        _rig.Refuse(ReviewsRig.Submit, "SND-REVIEW-011");
        var sheet = await _rig.Write(ReviewVerdict.RequestChanges, "Stop");
        _rig.Sindri.On(ReviewsRig.One, ReviewsRig.PageOf(1, ReviewsRig.New));
        await sheet.Submit.Run();
        Assert.Equal((true, false, "Stop"), (sheet.IsMoved, sheet.CanSubmit, sheet.Body));

        await sheet.Look.Run();
        Assert.Null(_rig.Tab.Sheet);
        Assert.True(_rig.Pull.IsDiff);
        await _rig.Pull.Review.Run();
        Assert.Same(sheet, _rig.Tab.Sheet);
        Assert.Equal((false, true, "Stop"), (sheet.IsMoved, sheet.CanSubmit, sheet.Body));

        _rig.Sindri.On(ReviewsRig.Submit, """{"already":false}""");
        await sheet.Submit.Run();
        Assert.Contains(ReviewsRig.New, _rig.Sindri.Sent[^1], StringComparison.Ordinal);
    });

    [Theory]
    [InlineData("SND-REVIEW-013", "looks like it contains a secret")]
    [InlineData("SND-REVIEW-014", "no")]
    [InlineData("SND-REVIEW-015", "retrying with the same draft is safe")]
    [InlineData("SND-AUTH-002", "Update Sindri on Studio to use Reviews.")]
    public void A_refusal_says_why_and_keeps_the_text(string code, string why) => UiPump.Run(async () =>
    {
        _rig.Refuse(ReviewsRig.Submit, code);
        var sheet = await _rig.Write(ReviewVerdict.Comment, "token");
        await sheet.Submit.Run();
        Assert.Contains(why, sheet.Problem, StringComparison.Ordinal);
        Assert.Equal(("token", true), (sheet.Body, sheet.CanSubmit));
    });

    [Fact]
    public void The_same_review_sent_again_keeps_its_id_and_another_one_gets_a_new_one() => UiPump.Run(async () =>
    {
        _rig.Refuse(ReviewsRig.Submit, "SND-REVIEW-015");
        var sheet = await _rig.Write(ReviewVerdict.Comment, "One");
        await sheet.Submit.Run();
        await sheet.Submit.Run();
        sheet.Body = "Two";
        await sheet.Submit.Run();
        var ids = _rig.Sindri.Sent.Select(static s => JsonElement.Parse(s).GetProperty("clientRequestId").GetString()).ToList();
        Assert.Equal(ids[0], ids[1]);
        Assert.NotEqual(ids[1], ids[2], StringComparer.Ordinal);
    });

    [Fact]
    public void Only_an_approval_may_be_empty_and_the_owners_own_takes_a_comment_only() => UiPump.Run(async () =>
    {
        var sheet = await _rig.Write(ReviewVerdict.Approve, string.Empty);
        Assert.True(sheet.CanSubmit);
        sheet.Choose(ReviewVerdict.RequestChanges);
        Assert.False(sheet.CanSubmit);
        sheet.Body = "   ";
        Assert.False(sheet.CanSubmit);

        var own = new ReviewsRig();
        own.Sindri.On(ReviewsRig.One, ReviewsRig.PageOf(1, ReviewsRig.Old, isYours: true));
        var comment = await own.Write(ReviewVerdict.Approve, "Note");
        Assert.Equal(["Comment"], comment.Verdicts.Select(static v => v.Label), StringComparer.Ordinal);
        Assert.Equal("Send comment", comment.SubmitLabel);
    });

    [Fact]
    public void Typed_words_are_asked_about_before_the_sheet_closes() => UiPump.Run(async () =>
    {
        var sheet = await _rig.Write(ReviewVerdict.Comment, "Words");
        Assert.False(_rig.Tab.CloseSheet());
        Assert.True(sheet.IsAskingDiscard);

        // A jump from another tab doesn't throw them away either.
        _rig.Context.OpenReview("acme/shop", 2);
        Assert.Equal("acme/shop#1", _rig.Pull.Id);
        Assert.Same(sheet, _rig.Tab.Sheet);

        await sheet.Discard.Run();
        Assert.Null(_rig.Tab.Sheet);
        Assert.Equal(string.Empty, sheet.Body);
    });

    [Fact]
    public void A_comment_goes_to_the_line_that_was_chosen_after_the_owner_check() => UiPump.Run(async () =>
    {
        var sheet = await Line();
        Assert.Equal("Line 2, removed", sheet.LineName);
        sheet.Text = "Why?";
        Assert.False(sheet.CanPost);
        await sheet.Next.Run();
        Assert.Equal(("Line 2, added", "+ new"), (sheet.LineName, sheet.LineText));
        Assert.False(sheet.HasNext);

        _rig.Owner.Passes = false;
        await sheet.Post.Run();
        Assert.Empty(_rig.Sindri.Sent);
        _rig.Owner.Passes = true;
        _rig.Sindri.On(ReviewsRig.Comment, """{"already":false,"unsure":true}""");
        await sheet.Post.Run();
        Assert.Contains("may be there", sheet.Problem, StringComparison.Ordinal);
        Assert.Equal("Why?", sheet.Text);
        _rig.Sindri.On(ReviewsRig.Comment, """{"already":true}""");
        await sheet.Post.Run();
        Assert.True(sheet.IsSent);
        var sent = JsonElement.Parse(_rig.Sindri.Sent[^1]);
        Assert.Equal((ReviewsRig.Old, "src/a.cs", 2), (sent.GetProperty("head").GetString(), sent.GetProperty("path").GetString(), sent.GetProperty("line").GetInt32()));
    });

    [Fact]
    public void A_fix_task_that_was_half_sent_is_finished_with_the_item_it_made() => UiPump.Run(async () =>
    {
        var sheet = await Line();
        sheet.Text = "Keep it";
        _rig.Sindri.On(ReviewsRig.Fix, """{"itemId":"ITM-7","posted":false,"postCode":"SND-REVIEW-006","postError":"posting failed","went":"waiting","session":null}""");
        await sheet.SendTask.Run();
        Assert.Contains("posting failed", sheet.Problem, StringComparison.Ordinal);
        Assert.False(sheet.HasNext);
        Assert.Contains("\"side\":\"old\"", _rig.Sindri.Sent[^1], StringComparison.Ordinal);
        _rig.Sindri.On(ReviewsRig.Fix, """{"itemId":"ITM-7","posted":true,"postCode":null,"postError":null,"went":"session","session":"claude"}""");
        await sheet.SendTask.Run();
        Assert.Contains("\"item\":\"ITM-7\"", _rig.Sindri.Sent[^1], StringComparison.Ordinal);
        Assert.True(sheet.IsSent);
    });

    [Fact]
    public void A_merge_takes_exactly_what_was_shown_after_the_owner_check() => UiPump.Run(async () =>
    {
        var sheet = await Merge(ReviewsRig.Old);
        Assert.Contains("acme/shop#1 into main", sheet.Question, StringComparison.Ordinal);
        _rig.Owner.Passes = false;
        await sheet.Merge.Run();
        Assert.Equal(0, _rig.Count(ReviewsRig.Merge));

        _rig.Owner.Passes = true;
        _rig.Sindri.On(ReviewsRig.Merge, """{"pull":"acme/shop#1","head":"x"}""");
        await sheet.Merge.Run();
        var sent = JsonElement.Parse(_rig.Sindri.Sent.Single());
        Assert.Equal(("crd_1", ReviewsRig.Old, "main"), (sent.GetProperty("card").GetString(), sent.GetProperty("head").GetString(), sent.GetProperty("base").GetString()));
        Assert.Equal("Merged acme/shop#1.", sheet.Said);
        Assert.False(sheet.CanMerge);
    });

    [Fact]
    public void A_merge_is_not_offered_for_a_commit_the_page_does_not_show_or_without_a_card() => UiPump.Run(async () =>
    {
        var moved = await Merge(ReviewsRig.New);
        Assert.False(moved.CanMerge);
        Assert.Contains("doesn't show", moved.Blocker, StringComparison.Ordinal);

        _rig.Sindri.On("GET /sindri/boards", """{"boards":[]}""");
        await moved.Check.Run();
        Assert.Contains("No board card", moved.Blocker, StringComparison.Ordinal);

        // A board that can't be read may hold the card, so nothing says that none does.
        _rig.Sindri.On("GET /sindri/boards", """{"boards":[{"id":"brd_1","name":"Shop","columns":[]}]}""");
        _rig.Sindri.Drop("GET /sindri/boards/brd_1");
        await moved.Check.Run();
        Assert.Null(moved.Blocker);
        Assert.NotNull(moved.Problem);
    });

    private async Task<ReviewFixSheetViewModel> Line()
    {
        var pull = await _rig.Open();
        await pull.Diff.Rows.OfType<DiffHunkRow>().First().Comment.Run();
        return Assert.IsType<ReviewFixSheetViewModel>(_rig.Tab.Sheet);
    }

    private async Task<ReviewMergeSheetViewModel> Merge(string head)
    {
        _rig.Sindri.On("GET /sindri/boards", """{"boards":[{"id":"brd_1","name":"Shop","columns":[]}]}""");
        _rig.Sindri.On("GET /sindri/boards/brd_1", """{"boards":null,"board":{"board":{"id":"brd_1","name":"Shop","columns":[]},"cards":[{"card":{"id":"crd_1","column":"Build","title":"x","primaryPr":"acme/shop#1"}}],"prOnly":[],"leftBehind":0}}""");
        _rig.Sindri.On(CardMerge, $$"""{"pull":"acme/shop#1","head":"{{head}}","review":"approved","blocker":null,"checks":"Passing","base":"main"}""");
        await (await _rig.Open()).Merge.Run();
        var sheet = Assert.IsType<ReviewMergeSheetViewModel>(_rig.Tab.Sheet);
        await sheet.Check.Run();
        return sheet;
    }
}
