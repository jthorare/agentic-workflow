using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>The project sheet's discard question and sheet-level card keys (#2967).</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectSheetKeysTests
{
    private readonly ProjectSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Esc_with_unsaved_edits_asks_Discard_changes_and_second_Esc_keeps_editing()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditTarget = "2026-02-01";

        Assert.True(sheet.HasUnsavedEdits);
        Assert.True(sheet.Escape());
        Assert.Equal((true, "Discard changes?", "Keep editing", "Discard"), (sheet.IsConfirmingDiscard, sheet.DiscardQuestion, sheet.KeepEditingText, sheet.DiscardText));

        Assert.True(sheet.Escape());
        Assert.Equal((false, true, "2026-02-01"), (sheet.IsConfirmingDiscard, sheet.IsEditing, sheet.EditTarget));
    }

    [Fact]
    public async Task Esc_with_an_untouched_edit_form_does_not_ask_to_discard()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();

        Assert.False(sheet.HasUnsavedEdits);
        Assert.False(sheet.Escape());
        Assert.False(sheet.IsConfirmingDiscard);
    }

    [Fact]
    public async Task Discard_drops_unsaved_edits_and_clears_the_question()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditTarget = "2026-02-01";
        Assert.True(sheet.Escape());

        sheet.Discard();

        Assert.Equal((false, false, false), (sheet.IsConfirmingDiscard, sheet.IsEditing, sheet.HasUnsavedEdits));
        Assert.Empty(_f.Server.ProjectWrites);
    }

    [Fact]
    public async Task Discard_does_nothing_while_a_save_is_in_flight()
    {
        _f.Server.CommandGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditTarget = "2026-02-01";
        Assert.True(sheet.Escape());
        var saving = sheet.Save(Token);

        sheet.Discard();

        Assert.True(sheet.IsConfirmingDiscard);
        _f.Server.CommandGate.SetResult();
        await saving;
        Assert.False(sheet.IsConfirmingDiscard);
    }

    [Fact]
    public async Task Sheet_key_O_opens_the_first_openable_link()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.True(sheet.PressSheetKey("O", Token));
        Assert.Equal(["https://linear.app/acme/project/5"], _f.Launcher.Opened, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Sheet_key_O_returns_false_when_no_link_can_be_opened()
    {
        _f.Serve(ProjectSheetFixture.Attached, c => c["links"] = new System.Text.Json.Nodes.JsonArray());
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.False(sheet.PressSheetKey("O", Token));
        Assert.Empty(_f.Launcher.Opened);
    }

    [Fact]
    public async Task Sheet_key_H_hides_a_led_project_and_ignores_while_editing()
    {
        _f.Serve(ProjectSheetFixture.Led, c => (c["origin"], c["name"], c["version"]) = ("led", "Checkout rewrite", 0));
        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);
        sheet.BeginEdit();
        Assert.False(sheet.PressSheetKey("H", Token));
        sheet.CancelEdit();

        Assert.True(sheet.PressSheetKey("H", Token));
        Assert.Equal((ProjectRoutes.Hide, new ProjectHide(ProjectSheetFixture.Led, Hidden: true, Version: 0)), Assert.Single(_f.Server.ProjectWrites));
    }

    [Fact]
    public async Task Sheet_key_Delete_asks_to_remove_an_owned_project()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.True(sheet.PressSheetKey("Delete", Token));
        Assert.True(sheet.IsConfirmingRemove);
        Assert.Empty(_f.Server.ProjectWrites);
    }

    [Theory]
    [InlineData("Shift+O")]
    [InlineData("Back")]
    public async Task Sheet_takes_the_row_spellings_of_open_and_remove(string key)
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.True(sheet.PressSheetKey(key, Token));
    }

    [Fact]
    public async Task Sheet_key_S_handles_only_when_state_can_be_set()
    {
        var attached = await _f.Opened(ProjectSheetFixture.Attached, Token);
        Assert.True(attached.PressSheetKey("S", Token));

        _f.Serve(ProjectSheetFixture.Led, c => c["origin"] = "led");
        var led = await _f.Opened(ProjectSheetFixture.Led, Token);
        Assert.False(led.PressSheetKey("S", Token));
    }

    [Fact]
    public async Task Sheet_keys_do_nothing_while_a_confirmation_is_open()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.AskRemove();

        Assert.False(sheet.PressSheetKey("O", Token));
        Assert.False(sheet.PressSheetKey("S", Token));
        Assert.False(sheet.PressSheetKey("Delete", Token));
    }
}
