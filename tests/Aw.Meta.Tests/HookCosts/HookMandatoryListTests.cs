using Aw.Meta.Core.HookCosts;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.HookCosts;

// The checked-in budget file lists every hook that can deny as one that must always run, so it never gets an over flag,
// in any session: also in one where it has not denied yet (issue 4630, item 2).
public sealed class HookMandatoryListTests
{
    private readonly InMemoryHookCostFiles _files = new();
    private readonly InMemoryHookBudgetStore _store = new() { Defaults = CheckedInBudgets.Text() };
    private readonly ManualClock _clock = new(A.At(60));

    [Theory, Trait("Lane", "unit")]
    [InlineData("block-destructive")]
    [InlineData("block-push-main")]
    [InlineData("detect-secrets")]
    [InlineData("done-gate")]
    [InlineData("scope-gate")]
    [InlineData("send-gate")]
    [InlineData("retry-gate")]
    [InlineData("dup-script-gate")]
    public async Task A_hook_that_can_deny_gets_no_flag_in_a_session_where_it_only_allowed(string hook)
    {
        // One call of 10 minutes that exited 0: over every checked-in durationMs budget, and no deny in the session.
        _files.Put("s-1", HookCostLine.Of(hook, us: 600_000_000), _clock.GetUtcNow());

        var result = await new HookBudgetCheck(_files, _store, _clock).Run(CancellationToken.None);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        var entry = Assert.Single(result.Value.Over);
        Assert.Equal((hook, HookBudgetKeys.DurationMs), (entry.Hook, entry.Key));
        Assert.False(entry.Flag);
        Assert.Empty(_store.Flags);
    }
}
