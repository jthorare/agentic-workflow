using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// The Stop hook's note of background work (issue 6198). Claude Code puts 'background_tasks' on the hook's stdin: the commands and agents that still run when a turn ends.
/// </summary>
public sealed class BackgroundWorkHookTests : IDisposable
{
    // Two Stop inputs of one real Claude Code 2.1.358 session with a background 'sleep': one while it ran, one after it ended (paths and ids cut). A task that ended leaves the list.
    private const string Running = """{"hook_event_name":"Stop","stop_hook_active":false,"last_assistant_message":"waiting","background_tasks":[{"id":"bdu9tmx7x","type":"shell","status":"running","description":"Sleep for 90 seconds in background","command":"sleep 90"}],"session_crons":[]}""";
    private const string Ended = """{"hook_event_name":"Stop","stop_hook_active":false,"last_assistant_message":"The background `sleep 90` finished with exit code 0.","background_tasks":[],"session_crons":[]}""";
    private const string Quoted = """{"hook_event_name":"Stop","last_assistant_message":"a \"background_tasks\":[{ that is only quoted","background_tasks":[],"session_crons":[]}""";

    private readonly string _home = Directory.CreateTempSubdirectory("aw-background-hook-").FullName;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private bool Has(string name) => File.Exists(Path.Combine(_home, LaunchFiles.Directory, name));

    private Task<string> Run(string command, string stdin) =>
        HookShell.Run(command, _home, A.FirstLaunchId, _home + "/result.json", stdin, TestContext.Current.CancellationToken);

    [Fact, Trait("Lane", "unit")]
    public async Task Stop_marks_background_work_while_it_runs_and_clears_the_mark_when_none_is_left()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the hooks are sh commands");

        _ = await Run(TurnHookCommands.Stop, Running);
        Assert.True(Has(LaunchFiles.BackgroundWorkName(A.FirstLaunchId)));
        Assert.True(Has(LaunchFiles.TurnEndedName(A.FirstLaunchId)), "the turn did end: a skill step still reads its result file then");

        _ = await Run(TurnHookCommands.Stop, Ended);
        Assert.False(Has(LaunchFiles.BackgroundWorkName(A.FirstLaunchId)));

        _ = await Run(TurnHookCommands.Stop, Quoted);
        Assert.False(Has(LaunchFiles.BackgroundWorkName(A.FirstLaunchId)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_wait_started_at_the_first_turn_end_that_left_work_and_a_prompt_does_not_reset_it()   // issue 6245
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the hooks are sh commands");
        var since = Path.Combine(_home, LaunchFiles.Directory, LaunchFiles.BackgroundSinceName(A.FirstLaunchId));
        var first = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        _ = await Run(TurnHookCommands.Stop, Running);
        File.SetLastWriteTimeUtc(since, first);
        _ = await Run(TurnHookCommands.Prompt(markers: false), """{"prompt":"still there?"}""");
        _ = await Run(TurnHookCommands.Stop, Running);

        Assert.Equal(first, File.GetLastWriteTimeUtc(since));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("tool")]
    [InlineData("done")]
    [InlineData("error")]
    public async Task The_wait_ends_when_the_agent_uses_a_tool_its_work_ends_or_the_turn_fails(string how)   // issue 6245
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the hooks are sh commands");
        _ = await Run(TurnHookCommands.Stop, Running);
        Assert.True(Has(LaunchFiles.BackgroundSinceName(A.FirstLaunchId)));

        _ = how switch
        {
            "tool" => await Run(TurnHookCommands.PreTool, "{}"),
            "done" => await Run(TurnHookCommands.Stop, Ended),
            _ => await Run(TurnHookCommands.StopFailure, """{"error":"server_error"}"""),
        };

        Assert.False(Has(LaunchFiles.BackgroundSinceName(A.FirstLaunchId)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_turn_an_API_error_ended_clears_the_mark()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the hooks are sh commands");

        _ = await Run(TurnHookCommands.Stop, Running);
        _ = await Run(TurnHookCommands.StopFailure, """{"error":"server_error"}""");

        Assert.False(Has(LaunchFiles.BackgroundWorkName(A.FirstLaunchId)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_turn_that_ends_well_removes_a_limit_mark_and_a_resume_keeps_it()   // issue 5953
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the hooks are sh commands");

        _ = await Run(TurnHookCommands.StopFailure, """{"error":"rate_limit"}""");
        _ = await Run(TurnHookCommands.Resumed, "{}");
        var resumed = Has(LaunchFiles.TurnFailedName(A.FirstLaunchId));
        _ = await Run(TurnHookCommands.Stop, "{}");

        Assert.Equal((true, false), (resumed, Has(LaunchFiles.TurnFailedName(A.FirstLaunchId))));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_resumed_session_has_none_of_the_work_the_one_before_it_left()   // issue 6913
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the hooks are sh commands");

        _ = await Run(TurnHookCommands.Stop, Running);
        _ = await Run(TurnHookCommands.Resumed, "{}");

        Assert.Equal((false, false), (Has(LaunchFiles.BackgroundWorkName(A.FirstLaunchId)), Has(LaunchFiles.BackgroundSinceName(A.FirstLaunchId))));
    }
}
