using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>What a skill session's prompt hook marks and says when its result file still asks the owner (issue 5956). It runs the real commands in 'sh', so the integration lane.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class PromptHookTests : IDisposable
{
    private const string Asks = """{"skill":"review","waiting":"which base branch?"}""";
    private const string Typed = """{"hook_event_name":"UserPromptSubmit","prompt":"yes, main"}""";

    private readonly string _home = Directory.CreateTempSubdirectory("aw-prompt-hook-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string ResultFile => Path.Combine(_home, "result.json");

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private bool Marked(string suffix) => File.Exists(Path.Combine(_home, LaunchFiles.Directory, A.FirstLaunchId.Value + suffix));

    private async Task<string> Prompt(string? result, string stdin = Typed, bool markers = true)
    {
        if (result is not null)
        {
            await File.WriteAllTextAsync(ResultFile, result, Token);
        }

        return await HookShell.Run(TurnHookCommands.Prompt(markers), _home, A.FirstLaunchId, ResultFile, stdin, Token);
    }

    [Theory]
    [InlineData(Asks)]
    [InlineData("""{ "report": { "kind": "waiting", "summary": "s", "question": "which?" } }""")]
    [InlineData("""{"report":{"kind":"ready_local","summary":"s"}}""")]
    public async Task The_owners_prompt_is_marked_and_hears_where_the_result_goes(string result)
    {
        Assert.Contains("overwrite " + ResultFile, await Prompt(result), StringComparison.Ordinal);
        Assert.Equal((true, true), (Marked(LaunchFiles.PromptedSuffix), Marked(LaunchFiles.OwnerPromptedSuffix)));
    }

    // why: Claude Code runs the prompt hook for these too; the first is a real payload's shape
    [Theory]
    [InlineData("""{"session_id":"s","hook_event_name":"UserPromptSubmit","prompt":"<task-notification>\n<task-id>b1</task-id>\n<status>completed</status>"}""")]
    [InlineData("""{"prompt": "<cross-session-message from=\"x\">hi</cross-session-message>"}""")]
    [InlineData("""{"prompt":"<agent-message from=\"x\">hi</agent-message>"}""")]
    [InlineData("""{"prompt":"<teammate-message teammate_id=\"x\">hi</teammate-message>"}""")]
    [InlineData("""{"prompt":"Another Claude session sent a message: hi"}""")]
    [InlineData("""{"prompt":"[Cross-session idle notice] \"builder\" is idle"}""")]
    [InlineData("""{"prompt":"[Cross-session delivery notice] Your message was held"}""")]
    public async Task An_automatic_prompt_starts_a_turn_and_is_not_the_owners(string stdin)
    {
        Assert.Empty(await Prompt(Asks, stdin));
        Assert.Equal((true, false), (Marked(LaunchFiles.PromptedSuffix), Marked(LaunchFiles.OwnerPromptedSuffix)));
    }

    [Theory]
    [InlineData("""{"prompt":"<pasted_content id=\"a1\">main</pasted_content>"}""")]
    [InlineData("""{"prompt":"why did \"prompt\":\"<task-notification>\" show up?"}""")]
    [InlineData("")]
    public async Task A_paste_or_a_mention_of_a_notice_is_still_the_owners(string stdin)
    {
        Assert.NotEmpty(await Prompt(Asks, stdin));
        Assert.True(Marked(LaunchFiles.OwnerPromptedSuffix));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"skill":"review","verdict":"PASS"}""")]
    [InlineData("""{"skill":"review","verdict":"PASS","waiting":"","report":null}""")]
    [InlineData("""{"report":{"kind":"done","summary":"s"}}""")]
    public async Task It_says_nothing_when_no_question_stands(string? result)
    {
        Assert.Empty(await Prompt(result));
        Assert.True(Marked(LaunchFiles.OwnerPromptedSuffix));
    }

    // why: a column's skill line is typed by Sindri (issue 6782), so it is no prompt of the owner and answers no question
    [Theory]
    [InlineData("""{"prompt":"/prChampion 42"}""")]
    [InlineData("""{"session_id":"s", "prompt": "/prChampion 42"}""")]
    // the shape a real Claude Code 2.1.358 window sent for a typed skill line, and for one given as the first argument
    [InlineData("""{"session_id":"s","transcript_path":"t","cwd":"c","hook_event_name":"UserPromptSubmit","prompt":"/prChampion 42"}""")]
    public async Task The_line_sindri_typed_itself_is_not_the_owners(string stdin)
    {
        _ = Directory.CreateDirectory(Path.Combine(_home, LaunchFiles.Directory));
        await File.WriteAllTextAsync(Path.Combine(_home, LaunchFiles.Directory, A.FirstLaunchId.Value + LaunchFiles.SindriLineSuffix), "/prChampion 42", Token);

        Assert.Empty(await Prompt(Asks, stdin));
        Assert.Equal((true, false), (Marked(LaunchFiles.PromptedSuffix), Marked(LaunchFiles.OwnerPromptedSuffix)));
        Assert.False(Marked(LaunchFiles.SindriLineSuffix));
    }

    // why: with no prompt of the owner yet, the turn's own mark must not stand in for one (a resumed session)
    [Fact]
    public async Task The_line_sindri_typed_first_is_no_prompt_the_owner_made()
    {
        _ = Directory.CreateDirectory(Path.Combine(_home, LaunchFiles.Directory));
        await File.WriteAllTextAsync(Path.Combine(_home, LaunchFiles.Directory, A.FirstLaunchId.Value + LaunchFiles.SindriLineSuffix), "/prChampion 42", Token);

        _ = await Prompt(Asks, """{"prompt":"/prChampion 42"}""");

        var files = new LaunchFileStore(new LauncherOptions(_home));
        _ = Assert.NotNull(files.PromptedAt(A.FirstLaunchId));
        Assert.Null(files.OwnerPromptedAt(A.FirstLaunchId));
    }

    [Fact]
    public async Task Another_prompt_than_the_line_sindri_typed_is_the_owners()
    {
        _ = Directory.CreateDirectory(Path.Combine(_home, LaunchFiles.Directory));
        await File.WriteAllTextAsync(Path.Combine(_home, LaunchFiles.Directory, A.FirstLaunchId.Value + LaunchFiles.SindriLineSuffix), "/prChampion 42", Token);

        Assert.NotEmpty(await Prompt(Asks, """{"prompt":"/prChampion 421"}"""));
        Assert.True(Marked(LaunchFiles.OwnerPromptedSuffix));
    }

    // why: a reply sent from the CLI or MCP already names the file in the typed line, so the hook says it no second time
    [Fact]
    public async Task It_says_nothing_when_the_prompt_already_names_the_result_file_or_the_session_is_no_skill_step()
    {
        Assert.Empty(await Prompt(Asks, $"{{\"prompt\":\"yes Then overwrite {ResultFile} with your final result JSON\"}}"));
        Assert.Empty(await Prompt(Asks, markers: false));
    }

    [Fact]
    public async Task Antigravity_hears_it_once_on_the_first_call_after_a_turn_end()
    {
        await File.WriteAllTextAsync(ResultFile, Asks, Token);
        using var hooks = JsonDocument.Parse(AntigravityTurnHooks.Render());
        var command = hooks.RootElement.GetProperty("aw:sindri-turn-hooks").GetProperty("PreInvocation")[0].GetProperty("command").GetString()!;
        Task<string> Call() => HookShell.Run(command, _home, A.FirstLaunchId, ResultFile, "{}", Token);

        Assert.Equal("{}", (await Call()).Trim());
        await File.WriteAllTextAsync(Path.Combine(_home, LaunchFiles.Directory, A.FirstLaunchId.Value + LaunchFiles.TurnEndedSuffix), string.Empty, Token);
        using var said = JsonDocument.Parse(await Call());

        Assert.Contains("AW_RESULT_FILE", said.RootElement.GetProperty("injectSteps")[0].GetProperty("systemMessage").GetProperty("systemMessage").GetString(), StringComparison.Ordinal);
        Assert.True(Marked(LaunchFiles.OwnerPromptedSuffix));
        Assert.Equal("{}", (await Call()).Trim());
    }
}
