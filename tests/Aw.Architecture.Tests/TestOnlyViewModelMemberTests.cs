using Aw.Architecture.Tests.Rules;

namespace Aw.Architecture.Tests;

/// <summary>ARCH-VMTESTONLY-001 (#4831): no Sindri UI view-model member exists only for tests, unless it is on the allow-list with a reason.</summary>
[Trait("Lane", "integration")]
public sealed class TestOnlyViewModelMemberTests
{
    private const string ViewModelPath = "src/Sindri/Aw.Sindri.Ui/ViewModels/Home/Sample.cs";

    [Fact]
    public void A_view_model_member_only_tests_reach_is_reported()
    {
        var src = new[] { (ViewModelPath, "namespace Aw.Sindri.Ui.ViewModels.Home;\npublic sealed class SampleViewModel\n{\n    public int Used { get; set; }\n    public string PlantedForTests { get; set; } = \"\";\n    public void Run() => Used++;\n}\n") };
        var tests = new[] { ("tests/X/SampleTests.cs", "var m = new SampleViewModel(); m.PlantedForTests = \"x\"; m.Run();") };

        Assert.Equal(["SampleViewModel.PlantedForTests"], TestOnlyViewModelMemberRules.Find(src, tests));
    }

    [Fact]
    public void A_member_a_src_file_or_a_binding_names_is_not_reported()
    {
        var src = new (string, string)[]
        {
            (ViewModelPath, "namespace Aw.Sindri.Ui.ViewModels.Home;\npublic sealed class SampleViewModel\n{\n    public string Title { get; set; } = \"\";\n    public string Bound { get; set; } = \"\";\n}\n"),
            ("src/Sindri/Aw.Sindri.Ui/Views/Sample.axaml", "<TextBlock Text=\"{Binding Bound}\" />"),
            ("src/Sindri/Aw.Sindri.Ui/Views/Sample.axaml.cs", "var t = vm.Title;"),
        };
        var tests = new[] { ("tests/X/SampleTests.cs", "Assert.Equal(\"\", vm.Title); Assert.Equal(\"\", vm.Bound);") };

        Assert.Empty(TestOnlyViewModelMemberRules.Find(src, tests));
    }

    [Fact]
    public void A_member_no_test_names_is_not_reported()
    {
        var src = new[] { (ViewModelPath, "namespace Aw.Sindri.Ui.ViewModels.Home;\npublic sealed class SampleViewModel\n{\n    public int Lonely { get; set; }\n}\n") };

        Assert.Empty(TestOnlyViewModelMemberRules.Find(src, [("tests/X/OtherTests.cs", "var x = 1;")]));
    }

    [Fact]
    public void Every_test_only_view_model_member_is_on_the_allow_list()
    {
        var offenders = TestOnlyViewModelMemberRules.Find(ReadTree("src", includeAxaml: true), ReadTree("tests", includeAxaml: false));
        var allowed = ReadAllowList();
        var unlisted = offenders.Where(o => !allowed.Contains(o)).ToList();
        var stale = allowed.Where(a => !offenders.Contains(a, StringComparer.Ordinal)).ToList();

        Assert.True(
            unlisted.Count == 0 && stale.Count == 0,
            (unlisted.Count == 0 ? string.Empty : $"{TestOnlyViewModelMemberRules.Id}: these view-model members are reached only by tests. Delete them (and the tests that need them) or paste each line into {AllowListName} with a reason:" + Environment.NewLine + string.Join(Environment.NewLine, unlisted.Select(u => $"{u}  # reason")) + Environment.NewLine)
            + (stale.Count == 0 ? string.Empty : $"These {AllowListName} lines no longer match a test-only member; remove them: " + string.Join(", ", stale)));
    }

    private const string AllowListName = "tests/Aw.Architecture.Tests/TestOnlyViewModelMembers.allow.txt";

    private static HashSet<string> ReadAllowList()
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in File.ReadAllLines(Path.Combine(Solution.RepoRoot, AllowListName)))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var hash = line.IndexOf('#', StringComparison.Ordinal);
            Assert.True(hash > 0 && line[(hash + 1)..].Trim().Length > 0, $"{AllowListName}: \"{line}\" needs a reason after #");
            set.Add(line[..hash].Trim());
        }

        return set;
    }

    private static List<(string Path, string Text)> ReadTree(string folder, bool includeAxaml)
    {
        var root = Path.Combine(Solution.RepoRoot, folder);
        Assert.True(Directory.Exists(root));
        var sep = Path.DirectorySeparatorChar;
        var files = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).ToList();
        if (includeAxaml)
        {
            files.AddRange(Directory.EnumerateFiles(root, "*.axaml", SearchOption.AllDirectories));
        }

        var found = files
            .Where(p => !p.Contains($"{sep}obj{sep}", StringComparison.Ordinal) && !p.Contains($"{sep}bin{sep}", StringComparison.Ordinal))
            .Select(p => (Path: Path.GetRelativePath(Solution.RepoRoot, p).Replace('\\', '/'), Text: File.ReadAllText(p)))
            .Where(f => !f.Path.StartsWith("tests/Aw.Architecture.Tests/", StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(found);
        return found;
    }
}
