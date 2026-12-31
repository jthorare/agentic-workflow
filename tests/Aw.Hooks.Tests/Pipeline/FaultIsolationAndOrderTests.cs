using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Features.Protocol;
using Aw.Hooks.Features.Protocol.Pipeline;
using Aw.Hooks.Host;
using Aw.Kernel.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Hooks.Tests.Pipeline;

public sealed class FaultIsolationAndOrderTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData("08", 8)]
    [InlineData("0800", 800)]
    [InlineData("0", 10000)]
    [InlineData("invalid", 10000)]
    public void Meta_sync_uses_decimal_milliseconds_and_a_bounded_default(string value, int expected)
        => Assert.Equal(expected, HookCall.SyncBudget(value));

    [Theory, Trait("Lane", "unit")]
    [InlineData("echo 'rm -rf /tmp/x'", 0)]
    [InlineData("rm -rf /tmp/x", 2)]
    [InlineData("echo 'AKIA" + "0123456789ABCDEF'", 2)]
    [InlineData("git push origin HEAD:main", 2)]
    public async Task Claude_scans_raw_secrets_and_unquoted_commands(string command, int expected)
    {
        await using var provider = Composition.Compose(new ServiceCollection(), _ => null, new FakeTimeProvider())
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var dispatch = scope.ServiceProvider.GetRequiredService<IService<DispatchHookRequest, EncodedHookOutput>>();
        var input = $$$"""{"tool_name":"Bash","tool_input":{"command":"{{{command}}}"}}""";
        var result = await dispatch.Handle(new(input, Options), TestContext.Current.CancellationToken);
        Assert.Equal(expected, result.Value.ExitCode);
        Assert.Empty(result.Value.Stdout);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_fault_in_matching_does_not_skip_guards_and_deny_skips_rewrites()
    {
        var calls = new List<string>();
        var log = new Log();
        var policy = new FailOpenPolicy(log);
        var envelope = new HookEnvelope { Provider = ProviderKind.Claude, Event = HookEventKind.PreToolUse, RawEventName = "PreToolUse", CanonicalJson = "{}" };
        var result = await policy.ExecutePipelineAsync(
            [new Handler("rtk", HookStage.Rewrite, calls), new Handler("broken", HookStage.SideEffect, calls),
             new Handler("guard", HookStage.Safety, calls), new Handler("slow", HookStage.Advisory, calls)],
            envelope, Options, TestContext.Current.CancellationToken);
        Assert.Equal(HookVerdict.Deny, result.Verdict);
        Assert.Equal(["guard", "slow"], calls);
        Assert.Equal(2, log.Count);
    }

    private static HookExecutionOptions Options => new() { Provider = ProviderKind.Claude, Event = HookEventKind.PreToolUse };

    private sealed class Log : IFailOpenLogWriter
    {
        public int Count { get; private set; }
        public void Write(FailOpenRecord record) => Count++;
    }

    private sealed class Handler(string name, HookStage stage, List<string> calls) : IHookHandler
    {
        public string Name => name;
        public HookStage Stage => stage;
        public bool Handles(HookEnvelope envelope) => name == "broken" ? throw new InvalidOperationException() : true;

        public Task<HookDecision> ExecuteAsync(HookEnvelope envelope, HookExecutionOptions options, CancellationToken cancellationToken)
        {
            calls.Add(name);
            return name == "slow" ? throw new OperationCanceledException() : Task.FromResult(HookDecision.Deny(name));
        }
    }
}
