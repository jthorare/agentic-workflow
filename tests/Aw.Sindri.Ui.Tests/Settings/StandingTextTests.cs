using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Instructions;

namespace Aw.Sindri.Ui.Tests.Settings;

/// <summary>Settings' standing instructions, one text: what Save writes, and what it never overwrites.</summary>
[Lane(TestLane.Unit)]
public sealed class StandingTextTests
{
    private readonly FakeSindriApi _server = new() { StandingAll = "Write plain English." };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<StandingInstructionsViewModel> Read()
    {
        var card = StandingInstructionsSamples.Card(_server);
        await card.Refresh(Token);
        return card;
    }

    [Fact]
    public async Task The_saved_text_is_shown_with_nothing_to_save()
    {
        var card = await Read();

        Assert.Equal("Write plain English.", card.General.Text);
        Assert.False(card.General.CanSave);
        Assert.False(card.General.IsReadOnly);
    }

    [Fact]
    public void Nothing_can_be_typed_before_the_text_is_read()
    {
        var card = StandingInstructionsSamples.Card(_server);

        Assert.True(card.General.IsReadOnly);
        Assert.False(card.General.CanSave);
    }

    [Fact]
    public async Task Save_writes_the_trimmed_text_and_says_so()
    {
        var card = await Read();
        card.General.Text = "  Open draft pull requests.\n";
        Assert.True(card.General.IsDirty);
        Assert.Equal(Labels.InstructionsNotSaved, card.General.Status);

        await card.General.Save(Token);

        var write = Assert.Single(_server.StandingWrites);
        Assert.Equal(("Open draft pull requests.", (string?)null), (write.Text, write.Board));
        Assert.Equal(Labels.InstructionsSaved, card.General.Status);
        Assert.False(card.General.CanSave);
    }

    [Fact]
    public async Task Saving_an_empty_text_says_it_was_removed()
    {
        var card = await Read();
        card.General.Text = " ";

        await card.General.Save(Token);

        Assert.Equal(string.Empty, _server.StandingAll);
        Assert.Equal(Labels.InstructionsRemoved, card.General.Status);
    }

    [Fact]
    public async Task While_the_write_runs_it_says_saving_and_a_second_save_does_nothing()
    {
        var card = await Read();
        var answer = new TaskCompletionSource();
        _server.StandingWriteHold = answer.Task;
        card.General.Text = "New.";

        var saving = card.General.Save(Token);

        Assert.Equal(Labels.InstructionsSaving, card.General.Status);
        Assert.False(card.General.CanSave);
        await card.General.Save(Token);
        answer.SetResult();
        await saving;
        _ = Assert.Single(_server.StandingWrites);
    }

    [Fact]
    public async Task A_read_asked_during_a_save_and_answered_after_it_is_dropped()
    {
        var card = await Read();
        var write = new TaskCompletionSource();
        _server.StandingWriteHold = write.Task;
        card.General.Text = "Mine.";
        var saving = card.General.Save(Token);
        var read = new TaskCompletionSource();
        _server.StandingReadHold = read.Task;
        var refresh = card.Refresh(Token);

        write.SetResult();
        await saving;
        read.SetResult();
        await refresh;

        Assert.Equal("Mine.", card.General.Text);
        Assert.Equal(Labels.InstructionsSaved, card.General.Status);
    }

    [Fact]
    public async Task Typing_the_old_text_again_ends_the_question_and_the_next_read_shows_the_saved_one()
    {
        var card = await Read();
        card.General.Text = "Mine.";
        _server.StandingAll = "Other.";
        await card.Refresh(Token);

        card.General.Text = "Write plain English.";
        Assert.False(card.General.HasConflict);
        await card.Refresh(Token);

        Assert.Equal("Other.", card.General.Text);
        Assert.Null(card.General.Theirs);
    }

    [Fact]
    public async Task A_read_that_finds_the_text_saved_takes_the_error_away()
    {
        var card = await Read();
        _server.StandingWriteError = new Error("SND-CLI-003", ErrorKind.Invalid, "Refused.");
        card.General.Text = "Mine.";
        await card.General.Save(Token);
        _server.StandingAll = "Mine.";

        await card.Refresh(Token);

        Assert.False(card.General.HasError);
    }

    [Fact]
    public async Task A_save_names_the_version_of_the_text_it_was_made_from()
    {
        var card = await Read();
        card.General.Text = "Mine.";

        await card.General.Save(Token);
        card.General.Text = "Mine again.";
        await card.General.Save(Token);

        Assert.Equal(
            [FakeSindriApi.StandingVersion("Write plain English."), FakeSindriApi.StandingVersion("Mine.")],
            _server.StandingWrites.Select(static w => w.BaseVersion));
    }

    [Fact]
    public async Task A_refused_save_shows_the_other_text_and_replacing_it_names_its_version()
    {
        var card = await Read();
        card.General.Text = "Mine.";
        _server.StandingAll = "Other.";

        await card.General.Save(Token);
        Assert.Equal("Other.", card.General.Theirs);
        await card.General.KeepMine(Token);

        Assert.Equal("Mine.", _server.StandingAll);
        Assert.Equal(FakeSindriApi.StandingVersion("Other."), Assert.Single(_server.StandingWrites).BaseVersion);
    }

    [Fact]
    public async Task A_refusal_because_somebody_saved_the_same_text_is_a_save()
    {
        var card = await Read();
        card.General.Text = "Mine.";
        _server.StandingAll = "Mine.";

        await card.General.Save(Token);

        Assert.False(card.General.HasConflict);
        Assert.False(card.General.IsDirty);
        Assert.Equal(Labels.InstructionsSaved, card.General.Status);
    }

    [Fact]
    public async Task An_older_Sindri_is_read_again_before_the_write()
    {
        _server.StandingHasVersions = false;
        var card = await Read();
        card.General.Text = "Mine.";
        _server.StandingAll = "Other.";

        await card.General.Save(Token);

        Assert.Equal("Other.", card.General.Theirs);
        Assert.Empty(_server.StandingWrites);
    }

    [Fact]
    public async Task A_text_changed_elsewhere_is_not_overwritten()
    {
        var card = await Read();
        card.General.Text = "Mine.";
        _server.StandingAll = "From the command line.";

        await card.General.Save(Token);

        Assert.Empty(_server.StandingWrites);
        Assert.True(card.General.HasConflict);
        Assert.Equal("From the command line.", card.General.Theirs);
        Assert.Equal("Mine.", card.General.Text);
        Assert.False(card.General.CanSave);
    }

    [Fact]
    public async Task Replace_with_mine_writes_after_the_person_saw_the_other_text()
    {
        var card = await Read();
        card.General.Text = "Mine.";
        _server.StandingAll = "Other.";
        await card.Refresh(Token);
        Assert.True(card.General.HasConflict);

        await card.General.KeepMine(Token);

        Assert.Equal("Mine.", _server.StandingAll);
        Assert.False(card.General.HasConflict);
    }

    [Fact]
    public async Task Use_the_saved_text_drops_mine()
    {
        var card = await Read();
        card.General.Text = "Mine.";
        _server.StandingAll = "Other.";
        await card.Refresh(Token);

        card.General.UseTheirs();

        Assert.Equal("Other.", card.General.Text);
        Assert.False(card.General.IsDirty);
        Assert.Empty(_server.StandingWrites);
    }

    [Fact]
    public async Task A_change_elsewhere_shows_when_nothing_was_typed()
    {
        var card = await Read();
        _server.StandingAll = "Other.";

        await card.Refresh(Token);

        Assert.Equal("Other.", card.General.Text);
        Assert.False(card.General.HasConflict);
        Assert.Equal(Labels.InstructionsChangedElsewhere, card.General.Status);
    }

    [Fact]
    public async Task A_refused_write_says_why_and_keeps_the_text()
    {
        var card = await Read();
        _server.StandingWriteError = new Error("SND-AUTH-002", ErrorKind.Forbidden, "Only you can change the standing instructions.");
        card.General.Text = "Mine.";

        await card.General.Save(Token);

        Assert.Contains("Only you can change", card.General.Error, StringComparison.Ordinal);
        Assert.Equal("Mine.", card.General.Text);
        Assert.True(card.General.CanSave);
    }

    [Fact]
    public async Task With_Sindri_down_a_save_says_so_and_keeps_the_text()
    {
        var card = await Read();
        card.General.Text = "Mine.";
        _server.GoDown();

        await card.General.Save(Token);

        Assert.Equal(Labels.InstructionsSaveDown, card.General.Error);
        Assert.Equal("Mine.", card.General.Text);
    }

    [Fact]
    public async Task A_text_over_the_limit_cannot_be_saved()
    {
        var card = await Read();

        card.General.Text = new string('a', 4001);

        Assert.True(card.General.IsOver);
        Assert.False(card.General.CanSave);
        Assert.Equal(Labels.InstructionsCount(4001, over: true), card.General.CountText);
    }

    [Fact]
    public async Task Discard_goes_back_to_the_saved_text()
    {
        var card = await Read();
        card.General.Text = "Mine.";

        card.General.Discard();

        Assert.Equal("Write plain English.", card.General.Text);
        Assert.False(card.General.IsDirty);
    }
}
