using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Page;

/// <summary>
/// The resume command a person copies (issue 6565): it first goes into the folder the session ran in, because Claude Code finds a session by that folder.
/// The folder is quoted for the shell, so a space, a quote or a dollar sign in its name can't split or change the line.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class EndedResumeFolderTests
{
    private const string Id = "aaaaaaaa-0000-4000-8000-000000000001";

    private readonly AgentsPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The golden's ended session, served with this folder (null: as an older server serves it, with no folder).
    private async Task<AgentsPageViewModel> Ended(string? cwd, Action<JsonObject>? edit = null)
    {
        _f.Serve(AgentsPageFixture.Edited(l =>
        {
            var ended = AgentsPageFixture.Golden("sessions", "recently-ended")["recentlyEnded"]![0]!.DeepClone().AsObject();   // why: the golden has one
            _ = ended.Remove("cwd");
            if (cwd is not null)
            {
                ended["cwd"] = cwd;
            }

            edit?.Invoke(ended);
            l["recentlyEnded"] = new JsonArray(ended);
        }));
        return await _f.Shown(Token);
    }

    [Theory]
    [InlineData("/work/api", "cd /work/api && claude --resume " + Id)]
    [InlineData("/work/my repo", "cd '/work/my repo' && claude --resume " + Id)]
    [InlineData("/work/it's", "cd '/work/it'\\''s' && claude --resume " + Id)]
    [InlineData("/work/$HOME;echo x", "cd '/work/$HOME;echo x' && claude --resume " + Id)]
    [InlineData("/work/a&b|c(d)*?<>`\\\"e", "cd '/work/a&b|c(d)*?<>`\\\"e' && claude --resume " + Id)]
    [InlineData("/work/~user#1!", "cd '/work/~user#1!' && claude --resume " + Id)]
    public async Task Copy_goes_into_the_sessions_folder_first_and_quotes_it_for_the_shell(string cwd, string line)
    {
        var row = Assert.Single((await Ended(cwd)).Ended);

        await row.Copy(Token);

        Assert.Equal((line, line), (row.ResumeCommand, _f.Clipboard.Text));
    }

    [Fact]
    public async Task The_row_still_shows_the_command_alone()
    {
        var row = Assert.Single((await Ended("/work/my repo")).Ended);

        Assert.Equal("claude --resume " + Id, row.ResumeText);
    }

    [Fact]
    public async Task With_no_folder_served_the_command_is_copied_as_before()
    {
        var row = Assert.Single((await Ended(cwd: null)).Ended);

        Assert.Equal("claude --resume " + Id, row.ResumeCommand);
    }

    [Fact]
    public async Task A_folder_with_a_line_break_leaves_no_command_to_copy()
    {
        var row = Assert.Single((await Ended("/work/a\necho x")).Ended);

        Assert.Equal((string.Empty, false, Labels.NoResumeCommand), (row.ResumeCommand, row.CanCopy, row.ResumeText));
    }

    [Fact]
    public async Task A_shell_sign_in_an_argument_is_quoted_too()
    {
        var page = await Ended("/work/api", static ended => ended["resume"] = new JsonArray("claude", "--resume", "a$(b)"));

        Assert.Equal("cd /work/api && claude --resume 'a$(b)'", Assert.Single(page.Ended).ResumeCommand);
    }

    [Fact]
    public async Task The_terminal_cards_Copy_resume_command_copies_the_same_line()
    {
        var page = await Ended("/work/my repo");

        Assert.Equal("cd '/work/my repo' && claude --resume " + Id, page.ResumeOf("claude-code/" + Id));
    }
}
