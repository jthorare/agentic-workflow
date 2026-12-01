using Aw.Meta.Core.Ports;
using Xunit;

namespace Aw.Meta.Testing;

/// <summary>The IHookBudgetStore contract, run against the in-memory fake and the file adapter.</summary>
public abstract class HookBudgetStoreContract
{
    /// <summary>A fresh store over an environment, plus a way to list the flag files that exist as "session.hook=text".</summary>
    /// <param name="environment">The environment variables that are set.</param>
    /// <returns>The store and the flag lister.</returns>
    protected abstract (IHookBudgetStore Store, Func<IReadOnlyList<string>> Flags) Create(IReadOnlyDictionary<string, string> environment);

    /// <summary>Before the first save the state reads as null.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Before_the_first_save_the_state_reads_as_null()
    {
        var (store, flags) = Create(new Dictionary<string, string>(StringComparer.Ordinal));

        var state = await store.State(CancellationToken.None);

        Expect.That(state.IsSuccess && state.Value is null, "null");
        Expect.That(flags().Count == 0, "no flags");
    }

    /// <summary>A saved state reads back as the same text, and the flags are exactly the last save's.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_save_keeps_the_state_and_makes_the_flags_exactly_the_given_ones()
    {
        var (store, flags) = Create(new Dictionary<string, string>(StringComparer.Ordinal));

        var first = await store.Save("{\"version\":1}", [new HookOverFlag("sess-a", "prompt-sort", "durationMs 5 4\n"), new HookOverFlag("sess-b", "done-gate", "calls 9 8\n")], CancellationToken.None);
        var both = flags();
        var second = await store.Save("{\"version\":1,\"over\":[]}", [new HookOverFlag("sess-b", "done-gate", "calls 10 8\n")], CancellationToken.None);
        var state = await store.State(CancellationToken.None);

        Expect.That(first.IsSuccess && second.IsSuccess, "both saves succeed");
        Expect.That(both.SequenceEqual(["sess-a.prompt-sort=durationMs 5 4\n", "sess-b.done-gate=calls 9 8\n"], StringComparer.Ordinal), "two flags after the first save");
        Expect.That(flags().SequenceEqual(["sess-b.done-gate=calls 10 8\n"], StringComparer.Ordinal), "one flag, rewritten, after the second save");
        Expect.That(state.IsSuccess && state.Value == "{\"version\":1,\"over\":[]}", "the second state");
    }

    /// <summary>The sources hold only the asked-for variables that are set and non-empty, and no box file when none was written.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_sources_hold_only_the_asked_variables_that_are_set()
    {
        var (store, _) = Create(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AW_HOOK_BUDGET_DONE_GATE_DURATIONMS"] = "12000",
            ["AW_HOOK_BUDGET_DONE_GATE_CALLS"] = string.Empty,
            ["AW_HOOK_BUDGET_OTHER_CALLS"] = "5",
        });

        var sources = await store.Sources(["AW_HOOK_BUDGET_DONE_GATE_DURATIONMS", "AW_HOOK_BUDGET_DONE_GATE_CALLS", "AW_HOOK_BUDGET_DONE_GATE_OUTBYTES"], CancellationToken.None);

        Expect.That(sources.IsSuccess && sources.Value.Overrides.Count == 1 && sources.Value.Overrides["AW_HOOK_BUDGET_DONE_GATE_DURATIONMS"] == "12000", "the one set variable");
        Expect.That(sources.Value.Box is null, "no box file");
        Expect.That(sources.Value.BoxPath.EndsWith("policy/hook-budgets.json", StringComparison.Ordinal), "the box file's path");
    }
}
