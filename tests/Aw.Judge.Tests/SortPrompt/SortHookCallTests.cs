using Aw.Judge.Core.Ids;
using Aw.Judge.Core.Ports;
using Aw.Judge.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Judge.Tests.SortPrompt;

// Issue 4256: the prompt-sort hook's decision row carries AW_HOOK_CALL like a question's; absent or malformed is null.
public sealed class SortHookCallTests : IDisposable
{
    private readonly TempStateDirectory _state = new();

    private async Task<HookCall?> SortedHookCall(string? hookCall)
    {
        var environment = new Dictionary<string, string>(StringComparer.Ordinal);
        if (hookCall is not null)
        {
            environment["AW_HOOK_CALL"] = hookCall;
        }

        var log = new InMemoryDecisionLog();
        var cli = new JudgeCli(_state)
        {
            Environment = environment,
            Overrides = services => services.AddSingleton<IDecisionLog>(log).AddSingleton<IBatchClassifier>(FakeBatchClassifier.Unavailable()),
        };

        var run = await cli.RunWithInput("""{"prompt":"make the page look like the screenshot","sessionId":"sess-1"}""", "prompt-sort");

        Assert.Equal(0, run.ExitCode);
        return Assert.Single(log.Decisions).HookCall;
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_sort_row_keeps_the_hook_call() =>
        Assert.Equal(HookCall.From("s-1:4242:1795510634.5"), await SortedHookCall("s-1:4242:1795510634.5"));

    [Fact, Trait("Lane", "integration")]
    public async Task A_malformed_hook_call_leaves_the_sort_row_without_one() =>
        Assert.Null(await SortedHookCall("not a hook call"));

    [Fact, Trait("Lane", "integration")]
    public async Task Without_AW_HOOK_CALL_the_sort_row_has_none() =>
        Assert.Null(await SortedHookCall(hookCall: null));

    public void Dispose() => _state.Dispose();
}
