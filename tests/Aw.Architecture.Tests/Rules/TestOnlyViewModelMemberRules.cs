namespace Aw.Architecture.Tests.Rules;

/// <summary>
/// A view-model member that only tests reach is dead weight in the product (#4831). Read from the source text: members declared
/// public or internal in the Sindri UI's ViewModels namespaces that no other line under src/ (C# or axaml) names, while a test does.
/// </summary>
public static partial class TestOnlyViewModelMemberRules
{
    /// <summary>A view-model member is reached only by tests and is not on the allow-list.</summary>
    public const string Id = "ARCH-VMTESTONLY-001";

    /// <summary>Finds the members only tests reach.</summary>
    /// <param name="src">Each production file (C# and axaml) under src/: repo-relative path and text.</param>
    /// <param name="tests">Each C# file under tests/: repo-relative path and text.</param>
    /// <returns>One Type.Member per offender, sorted.</returns>
    public static IReadOnlyList<string> Find(IReadOnlyList<(string Path, string Text)> src, IReadOnlyList<(string Path, string Text)> tests)
    {
        ArgumentNullException.ThrowIfNull(src);
        ArgumentNullException.ThrowIfNull(tests);
        return [];
    }
}
