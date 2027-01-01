using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>A toolkit folder in a throwaway home whose 'worktree-path.sh' answers '&lt;home&gt;/wt/&lt;name&gt;'.</summary>
internal static class FakeToolkit
{
    /// <summary>The folder the script answers for a worktree name.</summary>
    internal static string TreeOf(TempHome home, string name) => Path.Combine(home.Path, "wt", name);

    /// <summary>Writes the toolkit and returns the environment that points at it.</summary>
    /// <param name="home">The throwaway home.</param>
    /// <param name="first">Shell lines the script runs before it answers.</param>
    internal static Func<string, string?> Write(TempHome home, string first = "")
    {
        var toolkit = Path.Combine(home.Path, "toolkit");
        var shared = Directory.CreateDirectory(Path.Combine(toolkit, "skills", "_shared")).FullName;
        File.WriteAllText(Path.Combine(shared, "worktree-path.sh"), $"#!/usr/bin/env bash\n{first}\nprintf '%s\\n' \"{TreeOf(home, "$1")}\"\n");
        var environment = new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_TOOLKIT"] = toolkit, ["HOME"] = home.Path };
        return name => environment.GetValueOrDefault(name);
    }
}
