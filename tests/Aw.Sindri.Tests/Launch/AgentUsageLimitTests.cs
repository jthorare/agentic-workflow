using System.Diagnostics;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Boards;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.StartSession;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Claude Code's StopFailure hook says whether the API error was a usage limit (#5696).</summary>
[Lane(TestLane.Integration)]
public sealed class AgentUsageLimitTests
{
    [Theory]
    [InlineData("""{"hook_event_name":"StopFailure","error":"rate_limit"}""", "limit")]
    [InlineData("""{"hook_event_name":"StopFailure","error": "billing_error"}""", "limit")]
    [InlineData("""{"hook_event_name":"StopFailure","error":"invalid_request","error_details":"API Error: 400 unknown provider for model claude-opus-5-6"}""", "limit")]
    [InlineData("""{"hook_event_name":"StopFailure","error":"invalid_request","error_details":"400 {\"error\":{\"message\":\"unknown provider for model claude-opus-5-6\"}}"}""", "limit")]
    [InlineData("""{"hook_event_name":"StopFailure","error":"unknown","last_assistant_message":"API Error: 400 unknown provider for model claude-sonnet-5-6"}""", "limit")]
    [InlineData("""{"hook_event_name":"StopFailure","error":"server_error","last_assistant_message":"\"error\":\"rate_limit\""}""", "")]
    [InlineData("""{"hook_event_name":"StopFailure","error":"server_error","last_assistant_message":"Fix API Error: 400 unknown provider for model claude-opus-5-6"}""", "")]
    [InlineData("""{"hook_event_name":"StopFailure","error":"invalid_request","error_details":"API Error: 400 invalid_request_error"}""", "")]
    [InlineData("""{"hook_event_name":"StopFailure","error":"server_error","error_details":"500 internal","last_assistant_message":"saw API Error: 400 unknown provider for model claude-opus-5-6"}""", "")]
    [InlineData("""{"hook_event_name":"StopFailure","error":"server_error","last_assistant_message":"\"error_details\":\"API Error: 400 unknown provider for model claude-opus-5-6\""}""", "")]
    [InlineData("""{"hook_event_name":"StopFailure","error":"invalid_request","error_details":"API Error: 400 unknown provider for model "}""", "")]
    public async Task The_hook_marks_only_a_usage_or_billing_limit(string input, string expected)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the hooks are sh commands");
        using var home = new TempHome();
        await RunStopFailure(home.Path, "LCH-1", input);

        Assert.Equal(expected, await File.ReadAllTextAsync(Path.Combine(home.Path, "launches", "LCH-1.turn-failed"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_proxy_outage_400_marks_claude_out_in_agent_choices()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the hooks are sh commands");
        using var home = new TempHome();
        var launch = A.FirstLaunchId;
        await RunStopFailure(home.Path, launch.Value, """{"hook_event_name":"StopFailure","error":"invalid_request","error_details":"API Error: 400 unknown provider for model claude-opus-5-6"}""");

        var seen = new DateTimeOffset(2026, 1, 1, 11, 50, 0, TimeSpan.Zero);
        File.SetLastWriteTimeUtc(Path.Combine(home.Path, LaunchFiles.Directory, LaunchFiles.TurnFailedName(launch)), seen.UtcDateTime);

        var launches = new AgentLaunches();
        launches.Add(launch, "claude-code");
        var clock = new FakeTimeProvider(seen.AddMinutes(10));
        var catalog = new AgentCatalog([AgentEntries.ClaudeCode, AgentEntries.Codex, AgentEntries.Antigravity]);
        var stops = new AgentLimitStops(new LaunchFileStore(new LauncherOptions(home.Path)), launches, clock);
        var service = new ListAgentChoicesService(catalog, new FakeStartChecks(), new FakeModelCatalog(), [], stops, clock, UseKey.Picker(new InMemoryProfiles()));

        var claude = Assert.Single((await service.Handle(new ListAgentChoicesRequest(), TestContext.Current.CancellationToken)).Value.Agents, static a => string.Equals(a.Id.Value, "claude-code", StringComparison.Ordinal));
        Assert.Equal(AgentRoom.Out, claude.Room);
        Assert.Null(claude.PercentLeft);
        Assert.Null(claude.ResetsAt);
        Assert.Equal(seen, claude.ReadAt);
    }

    private static async Task RunStopFailure(string home, string launch, string input)
    {
        var start = new ProcessStartInfo("/bin/sh") { RedirectStandardInput = true, UseShellExecute = false };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add(TurnHookCommands.StopFailure);
        start.Environment["AW_SINDRI_HOME"] = home;
        start.Environment["AW_SINDRI_LAUNCH"] = launch;
        using var process = Process.Start(start)!;

        await process.StandardInput.WriteAsync(input);
        process.StandardInput.Close();
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
    }
}
