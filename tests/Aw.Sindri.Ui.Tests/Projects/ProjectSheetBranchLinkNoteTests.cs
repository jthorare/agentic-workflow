using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>#4564 part 2: when the server reports branches refilled from links on a cleared branch list, the sheet shows SourcesNote, keeps it across SSE refreshes, and clears it on edit or project switch.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectSheetBranchLinkNoteTests
{
    private const string RefilledJson =
        """{"accepted":{"commandId":"cmd_fake","sequence":41},"project":"prj_00000000000000000000000008","version":2,"name":"Mobile app","branchesFromLinks":[{"branch":"acme/api:feat/x","link":"https://github.com/acme/api/tree/feat/x"}]}""";

    private readonly ProjectSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static void WithBranch(JsonObject card) =>
        card["branches"] = new JsonArray(new JsonObject { ["repo"] = "acme/api", ["name"] = "feat/x", ["prefix"] = false });

    [Fact]
    public async Task Clearing_branches_shows_the_servers_moved_link_note_and_survives_refresh()
    {
        _f.Serve(ProjectSheetFixture.Attached, WithBranch);
        _f.Server.ProjectWriteAnswer = new RouteAnswer(HttpStatusCode.OK, RefilledJson);
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditBranches = string.Empty;
        sheet.EditLinks = "https://github.com/acme/api/tree/feat/x";

        await sheet.Save(Token);
        await sheet.Refresh(ProjectsFixture.Url, Token);

        Assert.Equal("acme/api:feat/x comes from the link https://github.com/acme/api/tree/feat/x", sheet.SourcesNote);
        Assert.Equal(string.Empty, sheet.Note);
    }

    [Fact]
    public async Task Starting_another_edit_or_switching_projects_clears_SourcesNote()
    {
        _f.Serve(ProjectSheetFixture.Attached, WithBranch);
        _f.Serve(ProjectSheetFixture.Led, c => c["origin"] = "led");
        _f.Server.ProjectWriteAnswer = new RouteAnswer(HttpStatusCode.OK, RefilledJson);
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditBranches = string.Empty;
        await sheet.Save(Token);
        Assert.NotEmpty(sheet.SourcesNote);

        sheet.BeginEdit();
        Assert.Equal(string.Empty, sheet.SourcesNote);

        sheet.EditBranches = string.Empty;
        await sheet.Save(Token);
        Assert.NotEmpty(sheet.SourcesNote);

        _ = await _f.Opened(ProjectSheetFixture.Led, Token);
        Assert.Equal(string.Empty, sheet.SourcesNote);
    }

    [Fact]
    public async Task Switching_projects_mid_save_does_not_stamp_SourcesNote_onto_the_other_project()
    {
        _f.Serve(ProjectSheetFixture.Attached, WithBranch);
        _f.Serve(ProjectSheetFixture.Led, c => c["origin"] = "led");
        _f.Server.ProjectWriteAnswer = new RouteAnswer(HttpStatusCode.OK, RefilledJson);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.CommandGate = gate;
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditBranches = string.Empty;

        var saving = sheet.Save(Token);
        _ = await _f.Opened(ProjectSheetFixture.Led, Token);
        gate.SetResult();
        await saving;

        Assert.Equal((ProjectSheetFixture.Led, string.Empty), (sheet.Id, sheet.SourcesNote));
    }

    [Fact]
    public async Task Saving_without_branchesFromLinks_keeps_SourcesNote_empty()
    {
        _f.Serve(ProjectSheetFixture.Attached, WithBranch);
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditBranches = string.Empty;

        await sheet.Save(Token);

        Assert.Equal(string.Empty, sheet.SourcesNote);
    }
}
