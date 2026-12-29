using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Mate;

/// <summary>The Mate's start report: one for each start, written by the agent's own SessionStart hook.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class MateStartReportTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("aw mate start ").FullName;   // a home with spaces

    public MateStartReportTests()
    {
        _ = Directory.CreateDirectory(Path.Combine(_home, "mate"));
    }

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private MateFolder Folder() => new(new FakeSindriHome(_home));

    [Fact]
    public async Task The_hook_reports_the_start_and_a_restart_of_Sindri_keeps_the_report()
    {
        var arguments = Start(hooked: true);
        Assert.False(Folder().Started());

        await RunHook(arguments);

        Assert.True(Folder().Started());
    }

    [Fact]
    public async Task The_next_start_does_not_count_by_the_report_of_the_one_before()
    {
        await RunHook(Start(hooked: true));

        _ = Start(hooked: true);

        Assert.False(Folder().Started());
    }

    [Fact]
    public void A_report_is_asked_for_only_when_one_was_expected()
    {
        Assert.True(Folder().Started());
        _ = Start(hooked: true);

        Assert.Empty(Start(hooked: false));

        Assert.True(Folder().Started());
    }

    private IReadOnlyList<string> Start(bool hooked) => Folder().ExpectStart(hooked).Value.Arguments;

    [Theory]
    [InlineData("""{"hook_event_name":"StopFailure","error":"rate_limit"}""", true)]
    [InlineData("""{"hook_event_name":"StopFailure","error":"billing_error"}""", true)]
    [InlineData("""{"hook_event_name":"StopFailure","error":"invalid_request","error_details":"API Error: 400 unknown provider for model claude-opus-4-6"}""", true)]
    [InlineData("""{"hook_event_name":"StopFailure","error":"unknown","error_details":"API Error: 400 {\"error\":{\"message\":\"unknown provider for model claude-opus-4-6\"}}"}""", true)]
    [InlineData("""{"hook_event_name":"StopFailure","error":"unknown","last_assistant_message":"API Error: 400 unknown provider for model claude-opus-4-6"}""", true)]
    [InlineData("""{"hook_event_name":"StopFailure","error":"server_error"}""", false)]
    [InlineData("""{"hook_event_name":"StopFailure","error":"server_error","last_assistant_message":"I explained API Error: 400 to the user"}""", false)]
    public async Task A_turn_that_ends_at_a_usage_limit_is_marked(string input, bool expected)
    {
        await RunHook(Start(hooked: true), "StopFailure", input);

        Assert.Equal(expected, Folder().LimitHit());
    }

    [Fact]
    public async Task A_new_prompt_and_a_new_start_take_the_limit_away()
    {
        const string Limit = """{"error": "rate_limit"}""";
        var arguments = Start(hooked: true);
        await RunHook(arguments, "StopFailure", Limit);
        await RunHook(arguments, "UserPromptSubmit", "{}");
        Assert.False(Folder().LimitHit());

        await RunHook(arguments, "StopFailure", Limit);
        _ = Start(hooked: true);

        Assert.False(Folder().LimitHit());
    }

    // as the agent runs it: the command of the settings file, by the shell
    private static async Task RunHook(IReadOnlyList<string> arguments, string hook = "SessionStart", string input = "")
    {
        Assert.Equal("--settings", arguments[0]);
        using var settings = JsonDocument.Parse(await File.ReadAllTextAsync(arguments[1], TestContext.Current.CancellationToken));
        var command = settings.RootElement.GetProperty("hooks").GetProperty(hook)[0].GetProperty("hooks")[0].GetProperty("command").GetString();
        using var shell = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/bin/sh", ["-c", command!]) { RedirectStandardInput = true, UseShellExecute = false })!;
        try
        {
            await using var stdin = shell.StandardInput;
            if (input.Length > 0)
            {
                await stdin.WriteAsync(input.AsMemory(), TestContext.Current.CancellationToken);
            }
        }
        catch (IOException)
        {
            // a hook that ignores stdin may exit before it reads
        }
        await shell.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, shell.ExitCode);
    }
}
