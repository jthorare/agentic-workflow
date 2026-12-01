using Aw.Kernel.Testing;
using Aw.Meta.Core.Ports;
using Aw.Meta.Infrastructure.Files;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Adapters;

namespace Aw.Meta.Tests.Ports;

[Lane(TestLane.Integration)]
public sealed class FileHookBudgetStoreContractTests : HookBudgetStoreContract, IDisposable
{
    private readonly TempDirectory _dir = new();

    private string Over => Path.Combine(_dir.Path, "meta", "hook-costs", "over");

    protected override (IHookBudgetStore Store, Func<IReadOnlyList<string>> Flags) Create(IReadOnlyDictionary<string, string> environment) =>
        (new FileHookBudgetStore(_dir.Path, name => environment.GetValueOrDefault(name)), () => Directory.Exists(Over)
            ? [.. Directory.EnumerateFiles(Over).Select(static path => $"{Path.GetFileName(path)}={File.ReadAllText(path)}").Order(StringComparer.Ordinal)]
            : []);

    [Fact]
    public async Task The_state_and_the_flags_live_under_meta_hook_costs()
    {
        var (store, _) = Create(new Dictionary<string, string>(StringComparer.Ordinal));

        _ = await store.Save("{}", [new HookOverFlag("sess-a", "prompt-sort", "durationMs 5 4\n")], CancellationToken.None);

        Assert.Equal("{}", await File.ReadAllTextAsync(Path.Combine(_dir.Path, "meta", "hook-costs", "state.json"), TestContext.Current.CancellationToken));
        Assert.True(File.Exists(Path.Combine(Over, "sess-a.prompt-sort")));
        Assert.Equal(["over", "state.json"], Directory.EnumerateFileSystemEntries(Path.Combine(_dir.Path, "meta", "hook-costs")).Select(static path => Path.GetFileName(path) ?? string.Empty).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_flag_whose_name_could_leave_the_folder_is_not_written()
    {
        var (store, flags) = Create(new Dictionary<string, string>(StringComparer.Ordinal));

        var saved = await store.Save("{}", [new HookOverFlag("../sess-a", "prompt-sort", "x"), new HookOverFlag("sess-a", "a/b", "x")], CancellationToken.None);

        Assert.True(saved.IsSuccess);
        Assert.Empty(flags());
    }

    [Fact]
    public async Task Two_flags_with_one_file_name_save_and_the_first_one_is_written()
    {
        // Session "sess-a" with hook "b.gate" and session "sess-a.b" with hook "gate" both name the file "sess-a.b.gate".
        var (store, flags) = Create(new Dictionary<string, string>(StringComparer.Ordinal));

        var saved = await store.Save("{}", [new HookOverFlag("sess-a", "b.gate", "calls 9 8\n"), new HookOverFlag("sess-a.b", "gate", "calls 7 6\n")], CancellationToken.None);

        Assert.True(saved.IsSuccess, saved.IsError ? saved.Error.Message : string.Empty);
        Assert.Equal(["sess-a.b.gate=calls 9 8\n"], flags());
        Assert.Equal("{}", await File.ReadAllTextAsync(Path.Combine(_dir.Path, "meta", "hook-costs", "state.json"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_sources_hold_the_box_file_and_the_checked_in_defaults()
    {
        var (store, _) = Create(new Dictionary<string, string>(StringComparer.Ordinal));
        _ = Directory.CreateDirectory(Path.Combine(_dir.Path, "policy"));
        await File.WriteAllTextAsync(Path.Combine(_dir.Path, "policy", "hook-budgets.json"), """{"default":{"calls":7}}""", TestContext.Current.CancellationToken);

        var sources = await store.Sources([], CancellationToken.None);

        Assert.Equal("""{"default":{"calls":7}}""", sources.Value.Box);
        Assert.Equal(Path.Combine(_dir.Path, "policy", "hook-budgets.json"), sources.Value.BoxPath);
        Assert.Contains("\"mandatory\"", sources.Value.Defaults, StringComparison.Ordinal);
        Assert.Contains("\"block-destructive\"", sources.Value.Defaults, StringComparison.Ordinal);
    }

    public void Dispose() => _dir.Dispose();
}
