using Aw.Kernel.Telemetry;
using Aw.Kernel.Telemetry.Testing;
using Aw.Kernel.Testing;
using Aw.Sindri.Host;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Tests.Server;

/// <summary>What 'sindri serve' writes to its log (#5742): the framework's lines for each request stay out unless a person asks for debug.</summary>
[Lane(TestLane.Unit)]
public sealed class ServeLoggingTests
{
    private const string Endpoint = "Microsoft.AspNetCore.Routing.EndpointMiddleware";

    private static readonly Action<ILogger, string, Exception?> _information = LoggerMessage.Define<string>(LogLevel.Information, new EventId(1), "{Text}");
    private static readonly Action<ILogger, string, Exception?> _warning = LoggerMessage.Define<string>(LogLevel.Warning, new EventId(2), "{Text}");

    [Fact]
    public void Request_lines_stay_out_of_the_log_and_warnings_and_our_own_lines_stay_in()
    {
        var log = Written(level: null);

        Assert.DoesNotContain("executing endpoint", log, StringComparison.Ordinal);
        Assert.DoesNotContain("status code 200", log, StringComparison.Ordinal);
        Assert.DoesNotContain("application started", log, StringComparison.Ordinal);
        Assert.Contains("a framework warning", log, StringComparison.Ordinal);
        Assert.Contains("our own line", log, StringComparison.Ordinal);
    }

    [Fact]
    public void Debug_brings_the_framework_lines_back() =>
        Assert.Contains("executing endpoint", Written("debug"), StringComparison.Ordinal);

    [Fact]
    public void A_higher_level_still_holds_for_the_framework() =>
        Assert.DoesNotContain("a framework warning", Written("error"), StringComparison.Ordinal);

    private static string Written(string? level)
    {
        var sink = new InMemoryLogSink();
        using var runtime = TelemetryRuntime.Start(Composition.Telemetry(name => string.Equals(name, TelemetryOptions.LevelVariable, StringComparison.Ordinal) ? level : null, TimeProvider.System) with { Sink = sink });
        _information(runtime.LoggerFactory.CreateLogger(Endpoint), "executing endpoint", null);
        _information(runtime.LoggerFactory.CreateLogger("Microsoft.AspNetCore.Http.Result.OkObjectResult"), "status code 200", null);
        _information(runtime.LoggerFactory.CreateLogger("Microsoft.Hosting.Lifetime"), "application started", null);
        _warning(runtime.LoggerFactory.CreateLogger(Endpoint), "a framework warning", null);
        _information(runtime.LoggerFactory.CreateLogger("Aw.Sindri.Host.Demo"), "our own line", null);
        runtime.Flush();
        return string.Join('\n', sink.Lines);
    }
}
