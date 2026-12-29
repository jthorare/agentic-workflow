using System.Diagnostics;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Claude Code's StopFailure hook says whether the API error was a usage limit (#5696).</summary>
[Lane(TestLane.Integration)]
public sealed class AgentUsageLimitTests
{
    [Theory]
    [InlineData("""{"hook_event_name":"StopFailure","error":"rate_limit"}""", "limit")]
    [InlineData("""{"hook_event_name":"StopFailure","error": "billing_error"}""", "limit")]
    [InlineData("""{"hook_event_name":"StopFailure","error":"invalid_request","error_details":"API Error: 400 unknown provider for model claude-opus-4-6"}""", "limit")]
    [InlineData("""{"hook_event_name":"StopFailure","error":"server_error","last_assistant_message":"\"error\":\"rate_limit\""}""", "")]
    [InlineData("""{"hook_event_name":"StopFailure","error":"server_error","last_assistant_message":"I explained API Error: 400 unknown provider for model"}""", "")]
    public async Task The_hook_marks_only_a_usage_or_billing_limit(string input, string expected)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the hooks are sh commands");
        using var home = new TempHome();
        var start = new ProcessStartInfo("/bin/sh") { RedirectStandardInput = true, UseShellExecute = false };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add(TurnHookCommands.StopFailure);
        start.Environment["AW_SINDRI_HOME"] = home.Path;
        start.Environment["AW_SINDRI_LAUNCH"] = "LCH-1";
        using var process = Process.Start(start)!;

        await process.StandardInput.WriteAsync(input);
        process.StandardInput.Close();
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected, await File.ReadAllTextAsync(Path.Combine(home.Path, "launches", "LCH-1.turn-failed"), TestContext.Current.CancellationToken));
    }
}
