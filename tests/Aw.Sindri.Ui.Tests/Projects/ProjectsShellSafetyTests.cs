using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>A row key or a palette entry acts only on the project it names (#2962, #2964).</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectsShellSafetyTests
{
    private const string Kitchen = "prj_0000000000000000000000000F";
    private const string Mobile = "prj_00000000000000000000000008";

    private readonly ProjectsShellFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Delete")]
    [InlineData("E")]
    public Task A_row_key_does_nothing_to_the_sheet_that_keeps_another_projects_typed_notes(string key) => UiThread.Run(async () =>
    {
        var shell = await _f.OnProjects(Token);
        Assert.True(shell.Projects.Select(Mobile));
        Assert.True(shell.Projects.Press("E"));
        await ProjectsShellFixture.Until(() => shell.ProjectSheet.NotesCard?.IsEditing == true, Token);
        shell.ProjectSheet.NotesCard!.Draft = "unsaved draft";   // why: verified non-null by Until above
        var focused = 0;
        shell.ProjectSheet.NotesFocusRequested += (_, _) => focused++;
        Assert.True(shell.Projects.Select(Kitchen));

        Assert.True(shell.Projects.Press(key));

        Assert.Equal((Mobile, false, 0, "unsaved draft"), (shell.ProjectSheet.Id, shell.ProjectSheet.IsConfirmingRemove, focused, shell.ProjectSheet.NotesCard.Draft));
    }, Token);

    [Fact]
    public Task A_re_read_keeps_the_palette_highlight() => UiThread.Run(async () =>
    {
        var shell = await _f.OnProjects(Token);
        Assert.True(shell.Projects.Select(Mobile));
        shell.Palette.Open();
        for (var i = 0; i < shell.Palette.Entries.Count && !string.Equals(shell.Palette.Selected?.Label, "Remove: Mobile app", StringComparison.Ordinal); i++)
        {
            shell.Palette.Move(1);
        }

        shell.Palette.RefreshDynamic();

        Assert.Equal(("Remove: Mobile app", true), (shell.Palette.Selected?.Label, shell.Palette.FollowsSelection));
    }, Token);

    [Fact]
    public Task The_palette_reads_the_projects_again_when_it_opens_away_from_Projects() => UiThread.Run(async () =>
    {
        var shell = await _f.Shell(Token);
        shell.Palette.Open();
        shell.Palette.Close();
        var list = JsonNode.Parse(GoldenFiles.Api("projects", "mixed"))!.AsObject();   // why: the golden is a JSON object
        var kitchen = list["projects"]!.AsArray().Single(p => string.Equals((string?)p!["id"], Kitchen, StringComparison.Ordinal))!;
        kitchen["name"] = "Garage";
        _f.Server.ProjectsAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, list.ToJsonString());

        shell.Palette.Open();

        Assert.Contains(shell.Palette.Entries, e => string.Equals(e.Label, "Open project Garage", StringComparison.Ordinal));
    }, Token);
}
