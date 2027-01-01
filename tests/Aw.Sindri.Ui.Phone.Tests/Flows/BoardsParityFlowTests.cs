using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>What the desktop's board shows and does, on the phone.</summary>
[Trait("Lane", "unit")]
public sealed class BoardsParityFlowTests : IDisposable
{
    private readonly BusyBoardRig _rig = new();

    private BoardsViewModel Tab => _rig.Tab;

    public void Dispose() => _rig.Dispose();

    [Fact]
    public async Task Boards_visualizations_render_rail_steps_automove_subtasks_pr_card_and_VoiceOver_labels()
    {
        var card = await _rig.Card();

        Assert.Equal("Todo: done, Agent: done, PR: waiting for you, Merged: not reached", card.Face.RailSpoken);
        Assert.Equal(["Plan the change", "Write the retry", "Review", "Wait for the checks"], card.Face.Steps.Select(static s => s.Label), StringComparer.Ordinal);
        Assert.Equal("Asks: three tries or five?", card.Face.Status);
        Assert.Contains("Three tries or five?", card.Face.Stop, StringComparison.Ordinal);
        Assert.Contains("A person moved this card", card.Face.AutoMove, StringComparison.Ordinal);
        Assert.Equal(["priority High", "due 2027-01-15", "export", "reliability"], card.Face.Badges.Select(static b => b.Text), StringComparer.Ordinal);
        Assert.Equal(["Count the failed tries", "Tell the owner after the last one"], card.Face.Subtasks.Select(static s => s.Title), StringComparer.Ordinal);
        Assert.Equal("acme/shop#88 · by dev · +120 −14 · Ready to merge", card.Face.Pull?.Line);
        Assert.Contains("Agent: done", Tab.Panes.Rows[0].Spoken, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_read_that_says_the_same_keeps_what_the_card_draws()
    {
        var card = await _rig.Card();
        var face = card.Face;
        var changed = new List<string?>();
        card.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await Tab.Load();

        Assert.Same(face, card.Face);
        Assert.DoesNotContain(nameof(PhoneBoardCard.Face), changed, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_merged_pull_request_ends_the_rail()
    {
        await Tab.Load();
        await Tab.Columns[3].Open.Run();

        var card = Assert.Single(Tab.Cards);
        Assert.Equal(BoardStageState.Done, card.Face.Rail[3].State);
        Assert.Equal("Merged", card.Face.Pull?.Line);
        Assert.False(card.CanMerge);
    }

    [Fact]
    public async Task The_strip_counts_the_cards_and_says_how_many_wait_for_the_owner()
    {
        await Tab.Load();

        Assert.Equal("7 cards · 1 running · 3 open PRs", Tab.Stats);
        Assert.Equal("1 needs you", Tab.Urgent);
    }

    [Fact]
    public async Task Boards_search_radar_buckets_empty_states_and_removed_finished_folds_work_with_Clear_CTA()
    {
        await Tab.Load();
        await Tab.ToggleSearch.Run();

        Tab.Query = "basket aw-377";
        var found = Assert.Single(Tab.Cards);
        Assert.Equal(("card_7", "In Review"), (found.Id, found.Chips[0].Text));
        Assert.DoesNotContain(Tab.Columns, static c => c.IsOn);

        Tab.Query = "nothing like this";
        Assert.Equal((true, "No card matches “nothing like this”"), (Tab.IsNoMatch, Tab.Empty));
        await Tab.ClearSearch.Run();
        Assert.Equal((false, 2), (Tab.IsNoMatch, Tab.Cards.Count));
        await Tab.ToggleSearch.Run();

        await Tab.LeftBehind!.Open.Run();
        Assert.Equal(["Ready to merge 1", "Review waiting 1", "CI failing 1"], Tab.Buckets.Select(static b => b.Label), StringComparer.Ordinal);
        await Tab.Buckets[0].Open.Run();
        Assert.Equal("card_1", Assert.Single(Tab.Cards).Id);
        await Tab.Buckets[0].Open.Run();
        Assert.Equal(3, Tab.Cards.Count);

        var past = await _rig.Open<PastCardsSheet>(Tab.Past);
        Assert.Contains("?finished=25", _rig.Sindri.Queries, StringComparer.Ordinal);
        Assert.Equal(("Removed (1)", "Finished (newest 2 of 31)"), (past.RemovedHead, past.FinishedHead));
    }

    [Fact]
    public async Task A_removed_card_can_be_put_back()
    {
        await Tab.Load();
        _rig.Sindri.On("POST /sindri/board-cards/archive", "{}");
        var past = await _rig.Open<PastCardsSheet>(Tab.Past);

        await past.Removed[0].Restore.Run();

        Assert.Equal("Try another queue is back on the board.", past.Note);
        Assert.Contains("\"archived\":false", Assert.Single(_rig.Sindri.Sent), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("auto-move")]
    [InlineData("pause")]
    [InlineData("remove-rule")]
    [InlineData("save")]
    [InlineData("archive")]
    [InlineData("merge")]
    [InlineData("remove-card")]
    public async Task Boards_host_automation_and_destructive_writes_require_BiometricGate_and_safe_first_confirm(string write)
    {
        var tap = await Guarded(write);

        _rig.Owner.IsAvailable = false;
        await tap.Run();
        Assert.Equal(BoardSheet.NoCheck, Tab.Sheet?.Problem);
        Assert.Empty(_rig.Owner.Asked);

        _rig.Owner.IsAvailable = true;
        _rig.Owner.Passes = false;
        await tap.Run();
        Assert.Equal(BoardSheet.NotConfirmed, Tab.Sheet?.Problem);
        Assert.Empty(_rig.Writes);

        _rig.Owner.Passes = true;
        await tap.Run();
        _ = Assert.Single(_rig.Writes);
        Assert.All(_rig.Owner.Asked, static m => Assert.Equal(UnlockMethod.Biometrics, m));
        Assert.All(_rig.Owner.Reasons, static r => Assert.StartsWith("Confirm with Touch ID — ", r, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_merge_sends_what_the_person_saw_also_when_the_head_moved_while_the_phone_asked()
    {
        var card = await _rig.Card();
        var sheet = await _rig.Open<CardMergeSheet>(card.Merge);
        _rig.Owner.Waits = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _rig.Sindri.On(BusyBoardRig.MergeWrite, """{"pull":"acme/shop#88","head":"4f2a91c77d0e1b2c3d4e5f60718293a4b5c6d7e8"}""");

        var merging = sheet.Merge.Run();
        _rig.Sindri.On(BusyBoardRig.MergeRead, BusyBoardRig.Said("/sindri/board-cards/card_1/merge").Replace("4f2a91c", "9999999", StringComparison.Ordinal));
        await sheet.Check.Run();
        await Tab.Load();
        _rig.Owner.Waits.SetResult(true);
        await merging;

        Assert.Equal("Confirm with Touch ID — Merge pull request (acme/shop#88 into main at 4f2a91c)", Assert.Single(_rig.Owner.Reasons));
        var sent = Assert.Single(_rig.Sindri.Sent);
        Assert.Contains("\"head\":\"4f2a91c77d0e1b2c3d4e5f60718293a4b5c6d7e8\"", sent, StringComparison.Ordinal);
        Assert.Contains("\"base\":\"main\"", sent, StringComparison.Ordinal);
        Assert.Equal((true, "Merged acme/shop#88."), (sheet.IsMerged, sheet.Note));
    }

    [Fact]
    public async Task A_merge_that_Sindri_refuses_after_the_check_says_why_and_has_to_be_read_again()
    {
        var card = await _rig.Card();
        var sheet = await _rig.Open<CardMergeSheet>(card.Merge);
        _rig.Refuse(BusyBoardRig.MergeWrite, "The pull request has a newer commit.");

        await sheet.Merge.Run();

        Assert.Contains("newer commit", sheet.Problem, StringComparison.Ordinal);
        Assert.Equal((false, true, false), (sheet.CanMerge, sheet.CanCheck, sheet.IsMerged));
        await sheet.Check.Run();
        Assert.True(sheet.CanMerge);
    }

    [Fact]
    public async Task A_blocked_merge_cannot_be_confirmed()
    {
        _rig.Sindri.On(BusyBoardRig.MergeRead, """{"pull":"acme/shop#88","head":"abc","blocker":"Checks are running.","base":"main"}""");
        var card = await _rig.Card();
        var sheet = await _rig.Open<CardMergeSheet>(card.Merge);

        await sheet.Merge.Run();

        Assert.Equal(("Checks are running.", false), (sheet.Blocker, sheet.CanMerge));
        Assert.Empty(_rig.Owner.Asked);
        Assert.Empty(_rig.Writes);
    }

    [Fact]
    public async Task An_edit_sends_only_what_changed_and_stays_typed_when_it_is_refused_or_closed()
    {
        var card = await _rig.Card();
        var sheet = await _rig.Open<EditCardSheet>(card.Edit);
        sheet.Priority = "Low";

        Assert.False(sheet.MayClose());
        Assert.True(sheet.AsksDiscard);
        await sheet.KeepEditing.Run();

        // the computer is away
        await sheet.Save.Run();
        Assert.Equal((BoardSheet.NoAnswer, "Low"), (sheet.Problem, sheet.Priority));
        Assert.Same(sheet, Tab.Sheet);

        _rig.Sindri.On("POST /sindri/board-cards/details", "{}");
        await sheet.Save.Run();
        Assert.Null(Tab.Sheet);
        var sent = _rig.Sindri.Sent[^1];
        Assert.Contains("\"priority\":\"Low\"", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("Keep the old bucket", sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_card_goes_into_the_shown_column_once()
    {
        await Tab.Load();
        _rig.Sindri.On("POST /sindri/board-cards", "{}");
        var sheet = await _rig.Open<AddCardSheet>(Tab.AddCard);
        sheet.Name = "  AW-9  ";

        await sheet.Add.Run();

        var sent = Assert.Single(_rig.Sindri.Sent);
        Assert.Contains("\"title\":\"AW-9\"", sent, StringComparison.Ordinal);
        Assert.Contains("\"column\":\"In Progress\"", sent, StringComparison.Ordinal);
        Assert.Contains("\"titleMayNameIssue\":true", sent, StringComparison.Ordinal);
        Assert.Null(Tab.Sheet);
    }

    [Theory]
    [InlineData("Pull request", "https://github.com/acme/shop/pull/12/files", "pr", "acme/shop#12")]
    [InlineData("Pull request", "acme/shop#12", "pr", "acme/shop#12")]
    [InlineData("Pull request", "#12", "pr", "acme/shop#12")]
    [InlineData("Branch", "fix/it", "branch", "acme/shop:fix/it")]
    [InlineData("Branch", "o/r:main", "branch", "o/r:main")]
    [InlineData("Web page", "https://example.com/a", "evidence", "https://example.com/a")]
    public void A_link_is_read_as_Sindri_takes_it(string kind, string typed, string sentKind, string reference) =>
        Assert.Equal((sentKind, reference), LinkCardSheet.Read(kind, typed, "acme/shop"));

    [Theory]
    [InlineData("Pull request", "https://example.com/acme/shop/pull/12")]
    [InlineData("Pull request", "next week")]
    [InlineData("Branch", "a b")]
    [InlineData("Web page", "http://example.com")]
    public void A_link_that_cannot_be_read_is_not_sent(string kind, string typed) => Assert.Null(LinkCardSheet.Read(kind, typed, repo: null));

    [Fact]
    public async Task CardProof_viewer_handles_loading_retry_and_missing()
    {
        _rig.Sindri.Drop("GET /sindri/board-cards/card_1/proof/new");
        var card = await _rig.Card();
        var sheet = await _rig.Open<CardProofSheet>(card.Proof);

        Assert.True(sheet.IsShown);
        Assert.Equal((true, null), (sheet.Pictures[0].Png is not null, sheet.Pictures[0].Problem));
        Assert.Equal((false, true), (sheet.Pictures[1].Png is not null, sheet.Pictures[1].Problem is not null));

        _rig.Sindri.On("GET /sindri/board-cards/card_1/proof/new", BusyBoardRig.Said("/sindri/board-cards/card_1/proof/new"));
        await sheet.Pictures[1].Load.Run();
        Assert.Equal((true, null), (sheet.Pictures[1].Png is not null, sheet.Pictures[1].Problem));

        _rig.Sindri.On("GET /sindri/board-cards/card_1/proof", "{}");
        await sheet.Again.Run();
        Assert.Equal((false, true), (sheet.IsShown, sheet.IsMissing));
    }

    [Fact]
    public async Task Boards_pr_card_opens_reviews_tab_and_ask_mate_hands_off_context()
    {
        var card = await _rig.Card();

        await card.Review.Run();
        await card.AskMate.Run();

        Assert.Equal(("acme/shop", 88), Assert.Single(_rig.Reviewed));
        var asked = Assert.Single(_rig.Asked);
        Assert.Equal(("brd_1", "card_1"), (asked.BoardId, asked.CardId));
        Assert.Contains(card.Title, asked.Prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_columns_show_what_runs_in_them_and_say_when_it_could_not_be_read()
    {
        _rig.Sindri.Drop(BusyBoardRig.Rules);
        await Tab.Load();
        Tab.Panes.IsWide = true;
        await Tab.ToggleKanban.Run();
        await Tab.ReloadRules.Fresh();
        Assert.NotNull(Tab.RulesProblem);

        _rig.Sindri.On(BusyBoardRig.Rules, BusyBoardRig.Said("/sindri/boards/brd_1/bindings"));
        await Tab.ReloadRules.Run();

        Assert.Null(Tab.RulesProblem);
        Assert.Equal(["To Do", "In Progress", "In Review", "Done"], Tab.Kanban.Select(static c => c.Name), StringComparer.Ordinal);
        Assert.Equal(["On enter: build"], Tab.Kanban[1].Rules, StringComparer.Ordinal);
        Assert.Equal(["On enter: review-pull-request (paused)"], Tab.Kanban[2].Rules, StringComparer.Ordinal);
    }

    // The button that sends the write, after the steps a person takes to it. Sindri would take every one of them.
    private async Task<PhoneCommand> Guarded(string write)
    {
        foreach (var route in (string[])["boards/brd_1/settings", "boards/brd_1/bindings", "boards/brd_1/bindings/bnd_1/state", "boards/brd_1/archive", "board-cards/archive"])
        {
            _rig.Sindri.On("POST /sindri/" + route, """{"sequence":1}""");
        }

        _rig.Sindri.On(BusyBoardRig.MergeWrite, """{"pull":"acme/shop#88","head":"4f2a91c"}""");
        var card = await _rig.Card();
        if (string.Equals(write, "merge", StringComparison.Ordinal))
        {
            return (await _rig.Open<CardMergeSheet>(card.Merge)).Merge;
        }

        if (string.Equals(write, "remove-card", StringComparison.Ordinal))
        {
            return (await _rig.Open<RemoveCardSheet>(card.Remove)).Remove;
        }

        var settings = await _rig.Open<BoardSettingsSheet>(Tab.Settings);
        settings.Workflow = string.Equals(write, "save", StringComparison.Ordinal) ? "nightly" : string.Empty;
        return write switch
        {
            "auto-move" => settings.ToggleAutoMove,
            "pause" => settings.Rules[0].Toggle,
            "remove-rule" => settings.Rules[0].Remove,
            "save" => settings.Save,
            _ => settings.Archive,
        };
    }
}
