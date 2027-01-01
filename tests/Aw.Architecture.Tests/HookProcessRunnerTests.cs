using Aw.Architecture.Tests.HookProcessFixtures;
using Aw.Architecture.Tests.Rules;

namespace Aw.Architecture.Tests;

/// <summary>ARCH-HOOK-PROC-001: every ProcessStartInfo in Aw.Hooks.* uses ArgumentList and UseShellExecute = false.</summary>
[Trait("Lane", "integration")]
public sealed class HookProcessRunnerTests
{
    private static readonly string[] _hookAssemblies = ["Aw.Hooks.Core", "Aw.Hooks.Features", "Aw.Hooks.Infrastructure", "Aw.Hooks.Host", "aw-hook"];

    private static IEnumerable<Type> HookTypes() =>
        Production.Assemblies
            .Where(static a => _hookAssemblies.Contains(a.GetName().Name, StringComparer.Ordinal))
            .SelectMany(static a => a.GetTypes());

    [Fact]
    public void Every_ProcessStartInfo_in_Aw_Hooks_uses_ArgumentList_and_UseShellExecute_false()
    {
        var types = HookTypes().ToList();
        Assert.NotEmpty(types);
        Verify.None(HookProcessRunnerRules.Check(types));
    }

    [Fact]
    public void Fixtures_detect_concatenated_Arguments_and_UseShellExecute_true()
    {
        Verify.None(HookProcessRunnerRules.Check([typeof(CleanHookRunnerFixture)]));
        var argViolations = HookProcessRunnerRules.Check([typeof(BadArgumentsFixture)]).ToList();
        Assert.Contains(argViolations, v => v.RuleId == HookProcessRunnerRules.Id && v.Found.Contains("set", StringComparison.OrdinalIgnoreCase));
        Verify.Exactly(
            HookProcessRunnerRules.Check([typeof(BadShellExecuteFixture)]),
            HookProcessRunnerRules.Id,
            "UseShellExecute = false");
    }
}
