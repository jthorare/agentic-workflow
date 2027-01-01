namespace Aw.Sindri.Ui.Tests.Theme;

/// <summary>The app's source files in the checkout the tests run from (found by walking up to AgenticWorkflow.slnx).</summary>
internal static class UiSource
{
    /// <summary>src/Sindri/Aw.Sindri.Ui.</summary>
    internal static string Library => Path.Combine(Root, "src", "Sindri", "Aw.Sindri.Ui");

    /// <summary>The UI design spec (docs/superpowers/specs/2026-10-11-sindri-ui-design.md).</summary>
    internal static string Spec => Path.Combine(Root, "docs", "superpowers", "specs", "2026-10-11-sindri-ui-design.md");

    /// <summary>The library's Theme folder.</summary>
    /// <summary>The screens spec (revision 8).</summary>
    internal static string ScreensSpec => Path.Combine(Root, "docs", "superpowers", "specs", "2026-10-13-sindri-ui-screens-design.md");

    internal static string Theme => Path.Combine(Library, "Theme");

    /// <summary>Every .axaml file of the UI projects (the library and its heads), outside bin and obj.</summary>
    internal static IEnumerable<string> Axaml => Files("*.axaml");

    /// <summary>Every .cs file of the UI projects, outside bin and obj.</summary>
    internal static IEnumerable<string> Code => Files("*.cs");

    private static IEnumerable<string> Files(string pattern) =>
        Directory.EnumerateDirectories(Path.Combine(Root, "src", "Sindri"), "Aw.Sindri.Ui*")
            .SelectMany(d => Directory.EnumerateFiles(d, pattern, SearchOption.AllDirectories))
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(p => string.Equals(p, "bin", StringComparison.Ordinal) || string.Equals(p, "obj", StringComparison.Ordinal)));

    /// <summary>The checkout's root (the folder with AgenticWorkflow.slnx).</summary>
    internal static string Root
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "AgenticWorkflow.slnx")))
                {
                    return dir.FullName;
                }
            }

            throw new InvalidOperationException("the tests run outside the checkout: no AgenticWorkflow.slnx above " + AppContext.BaseDirectory);
        }
    }
}
