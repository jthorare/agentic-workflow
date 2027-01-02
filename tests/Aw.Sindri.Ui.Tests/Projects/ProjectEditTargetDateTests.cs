using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>#3244: Project edit Target reads date words ("Dec 5", "next fri", "2026-12-05") live, disables Save on bad input, and sends yyyy-MM-dd.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectEditTargetDateTests
{
    private readonly ProjectSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Target_label_drops_the_iso_format_hint_while_add_project_keeps_it()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        var add = new ProjectAddViewModel(_f.Server, () => ProjectsFixture.Url);

        Assert.Equal(("Target date", "Target date (yyyy-mm-dd)"), (sheet.TargetLabel, add.TargetLabel));
    }

    [Fact]
    public async Task Typing_a_date_word_shows_the_read_date_keeps_Save_on_and_sends_iso()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();

        sheet.EditTarget = "Dec 5";

        Assert.Equal(("Sat 5 Dec 2026", string.Empty, true), (sheet.EditTargetPreview, sheet.EditTargetError, sheet.CanSave));
        await sheet.Save(Token);
        var change = Assert.IsType<ProjectChange>(Assert.Single(_f.Server.ProjectWrites).Body);
        Assert.Equal("2026-12-05", change.Target);
    }

    [Theory]
    [InlineData("next fri", "Fri 2 Jan 2026", "2026-01-02")]
    [InlineData("2026-12-05", "Sat 5 Dec 2026", "2026-12-05")]
    public async Task Typing_next_weekday_or_iso_date_shows_the_read_date_and_sends_iso(string typed, string preview, string iso)
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();

        sheet.EditTarget = typed;

        Assert.Equal((preview, string.Empty, true), (sheet.EditTargetPreview, sheet.EditTargetError, sheet.CanSave));
        await sheet.Save(Token);
        var change = Assert.IsType<ProjectChange>(Assert.Single(_f.Server.ProjectWrites).Body);
        Assert.Equal(iso, change.Target);
    }

    [Fact]
    public async Task Typing_an_unreadable_date_shows_an_error_and_turns_Save_off_until_cleared()
    {
        _f.Serve(ProjectSheetFixture.Attached, card => card["target"] = "2026-12-05");   // a Save that got through would clear this date
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();

        sheet.EditTarget = "soonish";

        Assert.Equal(string.Empty, sheet.EditTargetPreview);
        Assert.Contains("soonish", sheet.EditTargetError, StringComparison.Ordinal);
        Assert.False(sheet.CanSave);
        await sheet.Save(Token);
        Assert.Empty(_f.Server.ProjectWrites);

        sheet.EditTarget = string.Empty;

        Assert.Equal((string.Empty, string.Empty, true), (sheet.EditTargetPreview, sheet.EditTargetError, sheet.CanSave));
    }
}
