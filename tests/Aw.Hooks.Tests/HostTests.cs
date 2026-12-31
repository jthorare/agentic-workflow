using System.Text.Json;
using Aw.Hooks.Core.Errors;
using Aw.Hooks.Core.Ids;
using Aw.Hooks.Features.Protocol;
using Aw.Hooks.Host;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Kernel.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Hooks.Tests;

public sealed class HostTests
{
    private static readonly string _stateRoot = Path.Combine(Path.GetTempPath(), "aw-hooks-di-test");

    [Fact, Trait("Lane", "unit")]
    public void Every_registered_service_resolves_in_a_scope()
    {
        var services = Compose();
        var serviceTypes = services
            .Select(d => d.ServiceType)
            .Where(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IService<,>))
            .ToList();

        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _ = provider.GetRequiredService<TelemetryRuntime>();
        using var scope = provider.CreateScope();

        Assert.NotEmpty(serviceTypes);
        Assert.All(serviceTypes, t => Assert.NotNull(scope.ServiceProvider.GetRequiredService(t)));
    }

    [Fact, Trait("Lane", "unit")]
    public void Telemetry_is_composed_and_exports_nothing()
    {
        var services = Compose();
        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        var runtime = provider.GetRequiredService<TelemetryRuntime>();

        Assert.False(runtime.IsExporting);
        _ = Assert.Single(services, d => d.ServiceType == typeof(ILoggerFactory));
        Assert.Same(runtime.LoggerFactory, provider.GetRequiredService<ILoggerFactory>());
    }

    [Fact, Trait("Lane", "unit")]
    public void Log_level_comes_from_environment()
    {
        using var provider = Compose(logLevel: "warning").BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _ = provider.GetRequiredService<TelemetryRuntime>();

        var logger = provider.GetRequiredService<ILogger<HostTests>>();

        Assert.False(logger.IsEnabled(LogLevel.Information));
        Assert.True(logger.IsEnabled(LogLevel.Warning));
    }

    [Fact, Trait("Lane", "unit")]
    public void HooksErrors_catalogue_is_valid_and_has_twelve_codes()
    {
        _ = ErrorCatalogue.Validate(HooksErrors.All);
        Assert.Equal(12, HooksErrors.All.Count);
        Assert.Equal("AW-HOOK-001", HooksErrors.All[0].Code);
        Assert.Equal("AW-HOOK-012", HooksErrors.All[^1].Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void SafeId_validates_ascii_grammar_and_128_char_cap()
    {
        Assert.True(SafeId.TryFrom("sess-1_a.b", out var valid));
        Assert.Equal("sess-1_a.b", valid.Value);
        Assert.True(SafeId.TryFrom(new string('a', 128), out _));
        Assert.False(SafeId.TryFrom(new string('a', 129), out _));
        Assert.False(SafeId.TryFrom("../../etc", out _));
        Assert.False(SafeId.TryFrom(".leading-dot", out _));
        Assert.False(SafeId.TryFrom("caf\u00e9", out _));
        Assert.False(SafeId.TryFrom(string.Empty, out _));
    }

    [Fact, Trait("Lane", "unit")]
    public void SafeId_round_trips_through_json_converter()
    {
        var id = SafeId.From("sess_42.run");
        var options = new JsonSerializerOptions();
        var json = JsonSerializer.Serialize(id, options);
        Assert.Equal("\"sess_42.run\"", json);
        var back = JsonSerializer.Deserialize<SafeId>(json, options);
        Assert.Equal(id, back);
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SafeId>("\"../escape\"", options));
    }

    [Fact, Trait("Lane", "unit")]
    public void HookFlagParser_parses_all_fourteen_host_events_and_sandbox_flags()
    {
        string[] events =
        [
            "pre-tool-use", "post-tool-use", "post-tool-use-failure", "stop", "session-start",
            "session-end", "user-prompt-submit", "subagent-start", "subagent-stop",
            "permission-request", "notification", "teammate-idle", "after-agent-response",
            "before-mcp-execution", "pre-invocation",
        ];

        foreach (var slug in events)
        {
            var res = HookFlagParser.Parse([slug, "--provider", "claude", "--sandbox", "--exclude", "foo,bar"], sandboxEnvValue: null);
            Assert.True(res.IsSuccess, $"Expected '{slug}' to parse: {(res.IsSuccess ? "" : res.Error.Message)}");
            Assert.True(res.Value.Options.SandboxMode);
            Assert.True(res.Value.Options.IsExcluded("external-write-guard"));
            Assert.True(res.Value.Options.IsExcluded("record-teammate-name"));
            Assert.True(res.Value.Options.IsExcluded("scope-gate"));
            Assert.True(res.Value.Options.IsExcluded("send-gate"));
            Assert.True(res.Value.Options.IsExcluded("foo"));
            Assert.True(res.Value.Options.IsExcluded("bar"));
        }

        var envSandbox = HookFlagParser.Parse(["pre-tool-use", "--provider", "claude"], "1");
        Assert.True(envSandbox.IsSuccess);
        Assert.True(envSandbox.Value.Options.SandboxMode);
    }

    private static IServiceCollection Compose(string? logLevel = null)
        => Composition.Compose(
            new ServiceCollection(),
            name => name switch { "AW_STATE_DIR" => _stateRoot, "AW_LOG_LEVEL" => logLevel, _ => null },
            new FakeTimeProvider());
}
