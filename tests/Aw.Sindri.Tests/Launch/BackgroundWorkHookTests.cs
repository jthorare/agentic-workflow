using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing.Launch;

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
    public async Task A_turn_an_API_error_ended_clears_the_mark()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the hooks are sh commands");

        _ = await Run(TurnHookCommands.Stop, Running);
        _ = await Run(TurnHookCommands.StopFailure, """{"error":"server_error"}""");

        Assert.False(Has(LaunchFiles.BackgroundWorkName(A.FirstLaunchId)));
    }
}
