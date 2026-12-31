using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.SkillCatalog;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Sessions;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Columns that hold a list of skills (issue 6774): a card that enters gets the first one and no run starts.</summary>
public sealed partial class BoardColumnBindingTests
{
    private const string Doing = "In Progress";

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_that_enters_gets_the_columns_first_skill()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("fix-bug", ColumnSkillInput.Ticket), new BoardColumnSkill("review"));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");

        _ = await rig.PersonMoves(card.Id, Doing);

        var sent = Assert.Single(rig.Columns.Sent);
        Assert.Equal((card.Id, "fix-bug", ColumnSkillInput.Ticket), (sent.Card, sent.Skill, sent.Input));
        Assert.StartsWith("column:bnd_", sent.EventKey, StringComparison.Ordinal);
        Assert.EndsWith(":1:1", sent.EventKey, StringComparison.Ordinal);
        Assert.Empty(rig.Starter.Started);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_move_back_sends_it_again_with_a_new_key()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("review"));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");

        _ = await rig.PersonMoves(card.Id, Doing);
        _ = await rig.PersonMoves(card.Id, "To Do");
        _ = await rig.PersonMoves(card.Id, Doing);

        Assert.Equal(2, rig.Columns.Sent.Count);
        Assert.NotEqual(rig.Columns.Sent[0].EventKey, rig.Columns.Sent[1].EventKey, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_repeat_of_one_entry_keeps_its_key()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("review"));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        var entered = await rig.PersonMoves(card.Id, Doing);

        _ = await rig.Dispatcher.DispatchDetailed(new BoardBindingTransition(card.Id, entered.Version, BoardBindingRules.EventEnter, "To Do", Doing), Token);

        Assert.Equal(2, rig.Columns.Sent.Count);
        Assert.Equal(rig.Columns.Sent[0].EventKey, rig.Columns.Sent[1].EventKey);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_removed_and_restored_gets_one_line_with_the_entry_the_column_counts()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("review"));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        var moved = (await rig.Cards.Move(new BoardCardMoving(card.Id, Doing, card.Version), Token)).Value.Card;
        await rig.CatchUp();
        var removed = (await rig.Cards.SetRemoved(new BoardCardArchiving(card.Id, Archived: true, moved.Version), Token)).Value.Card;
        await rig.CatchUp();
        var restored = (await rig.Cards.SetRemoved(new BoardCardArchiving(card.Id, Archived: false, removed.Version), Token)).Value.Card;
        await rig.CatchUp();

        // the entry's dispatch runs after the card is back
        _ = (await rig.Dispatcher.DispatchTransition(new BoardBindingTransition(card.Id, restored.Version, BoardBindingRules.EventEnter, "To Do", Doing), Token)).Value;

        var counted = (await new CardHistoryEntries().Current((await rig.Cards.Get(card.Id, Token)).Value!, Token)).Value;
        var sent = Assert.Single(rig.Columns.Sent);
        Assert.EndsWith(string.Create(System.Globalization.CultureInfo.InvariantCulture, $":{counted.Entry}:1:1"), sent.EventKey, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_refused_skill_shows_its_reason_on_the_card()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("review"));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        rig.Columns.Refuses = SindriErrors.WakeSkillMissing.With("Claude Code loads no skill 'review'");

        _ = await rig.PersonMoves(card.Id, Doing);

        var shown = (await rig.Cards.Get(card.Id, Token)).Value!.Card;
        Assert.Equal(Doing, shown.Column);
        Assert.Equal(BoardAutoMoveReasons.SkillNotSent, shown.AutoMove?.Reason);
        Assert.Contains("loads no skill 'review'", shown.AutoMove?.Text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Another_errors_text_stays_out_of_the_ledger()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("review"));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        rig.Columns.Refuses = SindriErrors.InvalidInput.With("cannot read /srv/made-up/file");

        _ = await rig.PersonMoves(card.Id, Doing);

        var text = (await rig.Cards.Get(card.Id, Token)).Value!.Card.AutoMove?.Text;
        Assert.Contains("The card's agent could not be told.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("SND-", text, StringComparison.Ordinal);
        Assert.DoesNotContain("/srv", text, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("SND-WAKE-017", "Choose a repository, and the agent starts there.")]
    [InlineData("SND-WAKE-008", "An earlier message to this card may not have arrived. Check the agent's terminal, then release it.")]
    [InlineData("SND-WAKE-009", "The agent's app isn't installed or signed in on this computer. Sign in to it, then try again.")]
    [InlineData("SND-WAKE-010", "The agent is out of usage. Try again when it resets.")]
    [InlineData("SND-WAKE-011", "Three tries on this card failed. Look at its last agent before you try again.")]
    public async Task A_refused_first_start_says_in_plain_words_what_to_do(string code, string sentence)
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("review"));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        rig.Columns.Refuses = new Error(code, ErrorKind.Conflict, "made up: see /srv/made-up/file");

        _ = await rig.PersonMoves(card.Id, Doing);

        var text = (await rig.Cards.Get(card.Id, Token)).Value!.Card.AutoMove?.Text;
        Assert.Equal($"The column's skill was not sent. {sentence} Then move the card out of the column and back.", text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_that_is_added_into_the_column_gets_nothing()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("review"));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, Doing, "Fix crash", "ENG-12");

        _ = (await rig.Dispatcher.DispatchTransition(new BoardBindingTransition(card.Id, card.Version, BoardBindingRules.EventEnter, FromColumn: null, ToColumn: Doing), Token)).Value;

        Assert.Empty(rig.Columns.Sent);
    }

    // an older build meets these: a word no projection of its handles, and a settled decision with a reason and a field it doesn't know
    [Fact, Trait("Lane", "unit")]
    public async Task A_word_from_a_later_build_does_not_stall_the_views_live_or_on_replay()
    {
        var rig = await Rig.Start();
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        var slice = rig.Harness.Boards.Slice;
        var later = new BoardBindingSettled(card.Id, Moved: false, "reason-from-later", Doing);
        _ = (await slice.Store.Append(slice.Events.Entry("board.word.from.later", later, "later:1"), slice.Held.Current!, Token)).Value;
        _ = (await slice.Store.Append(slice.Events.Entry(EventTypes.BoardBindingSettled, later, "later:2"), slice.Held.Current!, Token)).Value;

        var after = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Another", "ENG-13");
        await rig.Restart();

        Assert.NotNull((await rig.Cards.Get(after.Id, Token)).Value);
        Assert.Null((await rig.Cards.Get(card.Id, Token)).Value!.Card.AutoMove);
        var recorded = slice.Store.Events.Last(static e => string.Equals(e.Envelope.Type, EventTypes.BoardBindingSettled, StringComparison.Ordinal));
        var wider = recorded with { Envelope = recorded.Envelope with { Payload = recorded.Envelope.Payload.Insert(1, "\"fieldFromLater\":\"x\",") } };
        Assert.Equal("reason-from-later", slice.Events.Payload<BoardBindingSettled>(wider).Value.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_hands_off_card_gets_nothing()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("review"));
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        var held = (await rig.Cards.SetHandsOff(new BoardCardFlagging(card.Id, HandsOff: true), Token)).Value;
        await rig.CatchUp();

        _ = await rig.PersonMoves(held.Card.Id, Doing);

        Assert.Empty(rig.Columns.Sent);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_build_without_this_skips_a_skills_rule()
    {
        var rig = await Rig.Start();

        await rig.SaveSkills(new BoardColumnSkill("review"));

        Assert.Equal(0, rig.Harness.Count(EventTypes.BoardBindingSaved));
        Assert.Equal(1, rig.Harness.Count(EventTypes.BoardColumnRuleSaved));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_save_replaces_the_columns_list_and_survives_a_restart()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("first"));
        await rig.SaveSkills(new BoardColumnSkill("tools:second", ColumnSkillInput.Path) { Output = "plan" });

        await rig.Restart();

        var rule = Assert.Single((await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value);
        Assert.Equal(new BoardColumnSkill("tools:second", ColumnSkillInput.Path) { Output = "plan" }, Assert.Single(rule.Skills!));
        Assert.Null(rule.Workflow);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(null, "enter", "two words")]
    [InlineData(null, "exit", "review")]
    [InlineData("bug-to-pr", "enter", "review")]
    public async Task A_skills_rule_that_cannot_work_is_not_saved(string? workflow, string on, string skill)
    {
        var rig = await Rig.Start();

        var saved = await rig.Bindings.Save(
            new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, Doing, on, workflow, Skills: [new BoardColumnSkill(skill)]), Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, saved.Error.Code);
        Assert.Equal(0, rig.Harness.Count(EventTypes.BoardColumnRuleSaved));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_skill_the_boards_repo_does_not_have_is_not_saved()
    {
        var rig = await Rig.Start();
        var board = await rig.BoardWithRepo("acme/api");

        var missing = await rig.SaveThroughService(board, "prChampoin");
        var cursor = await rig.SaveThroughService(board, "forCursor");
        var there = await rig.SaveThroughService(board, "prChampion");

        Assert.Equal(SindriErrors.InvalidInput.Code, missing.Error.Code);
        Assert.Contains("Claude Code, Codex and Antigravity load no skill 'prChampoin'", missing.Error.Message, StringComparison.Ordinal);
        Assert.Equal(SindriErrors.InvalidInput.Code, cursor.Error.Code);
        Assert.True(there.IsSuccess, there.IsError ? there.Error.Message : null);
        Assert.Equal(1, rig.Harness.Count(EventTypes.BoardColumnRuleSaved));
    }

    // why: a column holds cards of every agent, so the save asks for one that can run it; the card says when its own can't
    [Theory, Trait("Lane", "unit")]
    [InlineData("forCodex")]
    [InlineData("forAntigravity")]
    public async Task A_skill_that_only_another_agent_has_is_saved(string skill)
    {
        var rig = await Rig.Start();
        var board = await rig.BoardWithRepo("acme/api");

        var saved = await rig.SaveThroughService(board, skill);

        Assert.True(saved.IsSuccess, saved.IsError ? saved.Error.Message : null);
    }

    // why: with no repo there is no folder to look in, so the card says it when the line is sent
    [Fact, Trait("Lane", "unit")]
    public async Task A_board_without_a_repo_saves_the_skill_unchecked()
    {
        var rig = await Rig.Start();

        var saved = await rig.SaveThroughService(BoardCardsHarness.Bugs, "prChampoin");

        Assert.True(saved.IsSuccess, saved.IsError ? saved.Error.Message : null);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_list_says_when_the_boards_repo_has_no_copy_here()
    {
        var rig = await Rig.Start();

        var here = (await rig.ListSkills(await rig.BoardWithRepo("acme/api"))).Value;
        var other = BoardId.From("brd-away");
        await rig.Harness.Record(EventTypes.BoardCreated, new BoardCreated(other, "Away", DefaultBoard.Columns, "acme/away"), "board.created:" + other.Value);
        await rig.CatchUp();
        var away = (await rig.ListSkills(other)).Value;

        Assert.Equal(("acme/api", false), (here.Repo, here.NoCopy));
        Assert.Equal((null, true), (away.Repo, away.NoCopy));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_list_drops_a_name_nobody_can_type_and_scrubs_before_it_cuts()
    {
        var rig = await Rig.Start();
        var board = await rig.BoardWithRepo("acme/api");
        var long190 = new string('a', 195);
        var skills = new Listed([new("bad name; rm", "x"), new("fine", long190 + "hunter2secret and more")]);

        var listed = (await rig.ListSkills(board, skills, new ReplacingScrubber("hunter2secret", "[x]"))).Value;

        var only = Assert.Single(listed.Skills);
        Assert.Equal(("fine", long190 + "[x] a"), (only.Name, only.Description));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_list_needs_a_caller()
    {
        var rig = await Rig.Start();

        var refused = await rig.ListSkills(await rig.BoardWithRepo("acme/api"), signedIn: false);

        Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
    }

    private sealed class Listed(IReadOnlyList<InstalledSkill> skills) : IAgentSkills
    {
        public bool Installed(string agent, string skill, IReadOnlyList<string> projects, bool sandboxed) => false;

        public IReadOnlyList<InstalledSkill> List(IReadOnlyList<string> projects) => skills;
    }

    private sealed class OnlyPrChampion : IAgentSkills
    {
        public bool Installed(string agent, string skill, IReadOnlyList<string> projects, bool sandboxed) =>
            projects is ["/home/joi/code/api"]
            && (agent, skill) is ("claude-code", "prChampion") or ("codex", "forCodex") or ("antigravity", "forAntigravity") or ("cursor", "forCursor");

        public IReadOnlyList<InstalledSkill> List(IReadOnlyList<string> projects) => [new("prChampion", "Gets a pull request ready")];
    }

    private sealed partial class Rig
    {
        internal async Task<BoardId> BoardWithRepo(string repo)
        {
            var id = BoardId.From("brd-repo");
            await Harness.Record(EventTypes.BoardCreated, new BoardCreated(id, "Api", DefaultBoard.Columns, repo), "board.created:" + id.Value);
            Harness.Boards.Profile(new RepoEntry("api", "/home/joi/code/api"));
            _ = Harness.Boards.Tree.Checkout("/home/joi/code/api", "git@github.com:" + repo + ".git");
            await CatchUp();
            return id;
        }

        internal async Task<Result<ListColumnSkillsResponse>> ListSkills(BoardId board, IAgentSkills? skills = null, ITextScrubber? scrubber = null, bool signedIn = true)
        {
            var slice = Harness.Boards.Slice;
            var check = new ColumnSkillCheck(Bindings, new BoardRepos(slice.Profiles, Harness.Boards.Tree, slice.Clock, Harness.Boards.Seen), new OnlyPrChampion(), new PassThroughScrubber());
            using var human = signedIn ? Harness.Boards.Human() : null;
            return await new ListColumnSkillsService(check, skills ?? new OnlyPrChampion(), scrubber ?? new PassThroughScrubber(), slice.Callers).Handle(new ListColumnSkillsRequest(board.Value), Token);
        }

        internal async Task<Result<BoardBindingResponse>> SaveThroughService(BoardId board, string skill)
        {
            var slice = Harness.Boards.Slice;
            var repos = new BoardRepos(slice.Profiles, Harness.Boards.Tree, slice.Clock, Harness.Boards.Seen);
            var service = new SaveBoardBindingService(
                Bindings, Harness.Boards.Views.Progress, slice.Callers, new ColumnSkillCheck(Bindings, repos, new OnlyPrChampion(), new PassThroughScrubber()));
            using (Harness.Boards.Human())
            {
                return await service.Handle(
                    new SaveBoardBindingRequest(board.Value, Doing, BoardBindingRules.EventEnter, Workflow: null, Skills: [new BoardColumnSkill(skill)]), Token);
            }
        }
    }

    private sealed partial class Rig
    {
        internal async Task SaveSkills(params BoardColumnSkill[] skills)
        {
            _ = (await Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, Workflow: null, Skills: skills), Token)).Value;
            await CatchUp();
        }

        internal async Task<BoardCardRow> PersonMoves(BoardCardId card, string column)
        {
            BoardCardRow moved;
            var before = (await Cards.Get(card, Token)).Value!.Card;
            using (Harness.Boards.Human())
            {
                moved = (await Cards.Move(new BoardCardMoving(card, column, before.Version), Token)).Value.Card;
            }

            await CatchUp();
            _ = (await Dispatcher.DispatchTransition(new BoardBindingTransition(card, moved.Version, BoardBindingRules.EventEnter, before.Column, column), Token)).Value;
            await CatchUp();
            return moved;
        }
    }
}
