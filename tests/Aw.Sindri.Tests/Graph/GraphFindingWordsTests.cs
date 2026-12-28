using System.Text.RegularExpressions;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Tests.Graph;

/// <summary>A new finding code also needs a row in the app's src/Sindri/Aw.Sindri.Ui/ViewModels/Workflows/WorkflowFindingWords.cs; the author of a check runs this project, not the app's tests.</summary>
[Lane(TestLane.Unit)]
public sealed partial class GraphFindingWordsTests
{
    // a whole code, or the prefix the validator completes with -001 and -002
    [GeneratedRegex("\"(?<code>GRAPH-[A-Z]+(?:-[0-9]{3})?)\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Code { get; }

    [Fact]
    public void Every_finding_code_has_words_in_WorkflowFindingWords_cs()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "AgenticWorkflow.slnx")))
        {
            root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("no AgenticWorkflow.slnx above the test binaries");
        }

        var words = File.ReadAllText(Path.Combine(root, "src", "Sindri", "Aw.Sindri.Ui", "ViewModels", "Workflows", "WorkflowFindingWords.cs"));
        var missing = Directory.EnumerateFiles(Path.Combine(root, "src", "Sindri", "Aw.Sindri.Core", "Graph", "Validation"), "*.cs")
            .SelectMany(static file => Code.Matches(File.ReadAllText(file)).Select(static m => m.Groups["code"].Value))
            .SelectMany(static code =>
            {
                string[] full = char.IsAsciiDigit(code[^1]) ? [code] : [code + "-001", code + "-002"];
                return full;
            })
            .Where(code => !words.Contains($"[\"{code}\"]", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.Empty(missing);
    }
}
