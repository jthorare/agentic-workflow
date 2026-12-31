using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>The project sheet draws Linear's text plain (boards spec D5): a project's name, description and lead lose escape sequences, control characters and bidirectional marks; the owner's own notes are left as written.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectSheetLinearTextTests
{
    private readonly ProjectSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_name_the_description_and_the_lead_are_drawn_without_escape_sequences_controls_or_bidi_marks()
    {
        _f.Serve(ProjectSheetFixture.Attached, c =>
        {
            c["name"] = "Mobile\u001B[31m app\u202E";
            c["description"] = "Ship\u0007 the\u001B]0;title\u0007 app.\r\n\r\n![logo](https://img.example/l.png) \u2066second\u2069 paragraph\u0000";
            c["lead"]!["name"] = "Sam\u200F Lee\u009B1m";
        });

        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Equal(("Mobile app", "Lead: Sam Lee"), (sheet.Heading, sheet.LeadText));
        Assert.Equal("Ship the app.\n\n![logo](https://img.example/l.png) second paragraph", sheet.Description);
    }

    [Fact]
    public async Task A_description_of_nothing_but_control_characters_is_no_description()
    {
        _f.Serve(ProjectSheetFixture.Attached, c => c["description"] = "\u001B[2J\u0007 \r\n");

        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Null(sheet.Description);
    }

    [Fact]
    public async Task The_owners_notes_are_shown_as_written()
    {
        _f.Serve(ProjectSheetFixture.Attached, c => c["notes"] = "Line one\n\tindented");

        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Equal("Line one\n\tindented", sheet.Notes);
    }

    [Fact]
    public async Task An_edit_of_a_card_whose_linear_text_was_cleaned_sends_only_the_owners_change_and_never_the_cleaned_name()
    {
        _f.Serve(ProjectSheetFixture.Attached, c => c["name"] = "Mobile\u001B[31m app");
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditTarget = "2026-02-01";

        await sheet.Save(Token);

        var change = Assert.IsType<ProjectChange>(Assert.Single(_f.Server.ProjectWrites).Body);
        Assert.Equal((1L, null, "2026-02-01"), (change.Version, change.Name, change.Target));
        Assert.Equal(("Mobile app", false), (sheet.Heading, sheet.IsEditing));
    }
}
