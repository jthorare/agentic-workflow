using Aw.Meta.Infrastructure.Files;

namespace Aw.Meta.Tests.HookCosts;

/// <summary>The checked-in budget defaults (config/policy/hook-budgets.json), as built into aw-meta.</summary>
internal static class CheckedInBudgets
{
    /// <summary>Reads the file's text from the Infrastructure assembly.</summary>
    internal static string Text()
    {
        using var stream = typeof(FileHookBudgetStore).Assembly.GetManifestResourceStream("hook-budgets.json");
        Assert.NotNull(stream);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
