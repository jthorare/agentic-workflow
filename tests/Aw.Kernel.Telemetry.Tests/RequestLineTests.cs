using Aw.Kernel.Telemetry.Testing;
using Aw.Kernel.Testing;
using Microsoft.Extensions.Logging;

namespace Aw.Kernel.Telemetry.Tests;

[Lane(TestLane.Unit)]
public sealed class RequestLineTests
{
    [Fact]
    public void A_request_line_with_its_query_string_never_reaches_the_log()
    {
        using var h = new Harness(level: LogLevel.Debug);

        h.Logger(TelemetryRuntime.RequestLineCategory).Emit(LogLevel.Information, "Request starting HTTP/1.1 GET http://127.0.0.1:1/sindri/context/query?q=zebra-quokka - - -");
        h.Logger(TelemetryRuntime.RequestLineCategory).Emit(LogLevel.Warning, "a request warning stays");
        h.Logger("Aw.Demo").Emit(LogLevel.Debug, "other categories keep their level");

        var everything = h.Everything();
        Assert.DoesNotContain("zebra-quokka", everything, StringComparison.Ordinal);
        Assert.Contains("a request warning stays", everything, StringComparison.Ordinal);
        Assert.Contains("other categories keep their level", everything, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(LogLevel.Information, false, true)]
    [InlineData(LogLevel.Debug, true, true)]
    [InlineData(LogLevel.Error, false, false)]
    public void A_quiet_category_logs_from_warning_at_the_default_level_only(LogLevel level, bool information, bool warning)
    {
        using var runtime = TelemetryRuntime.Start(new TelemetryOptions { ServiceName = "aw-test", Sink = new InMemoryLogSink(), MinimumLevel = level, QuietCategories = ["Loud.Framework"] });
        var logger = runtime.LoggerFactory.CreateLogger("Loud.Framework.Routing");

        Assert.Equal((information, warning), (logger.IsEnabled(LogLevel.Information), logger.IsEnabled(LogLevel.Warning)));
    }

    [Fact]
    public void A_trace_capped_category_writes_nothing_below_debug_even_at_trace()
    {
        using var h = new Harness(level: LogLevel.Trace);

        h.Logger("ModelContextProtocol.Server.McpServer").Emit(LogLevel.Trace, "transport received message: zebra-quokka");
        h.Logger("ModelContextProtocol.Server.McpServer").Emit(LogLevel.Debug, "a debug line stays");
        h.Logger("Aw.Demo").Emit(LogLevel.Trace, "other categories keep trace");

        var everything = h.Everything();
        Assert.DoesNotContain("zebra-quokka", everything, StringComparison.Ordinal);
        Assert.Contains("a debug line stays", everything, StringComparison.Ordinal);
        Assert.Contains("other categories keep trace", everything, StringComparison.Ordinal);
    }
}
