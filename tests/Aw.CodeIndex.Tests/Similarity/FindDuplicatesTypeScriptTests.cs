using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Testing;

namespace Aw.CodeIndex.Tests.Similarity;

[Trait("Lane", "unit")]
public sealed class FindDuplicatesTypeScriptTests
{
    private const string Pricing = """
        export const lineTotal = (lines: Line[], taxRate: number): number => {
          let total = 0;
          for (const line of lines) {
            if (line.refunded) {
              continue;
            }
            total += line.price * line.quantity - line.discount;
          }
          return roundMoney(total * (1 + taxRate));
        };

        export const clamp = (n: number) => Math.min(Math.max(n, 0), 100);
        """;

    private static string WithoutClamp(string text) => text.Replace("export const clamp = (n: number) => Math.min(Math.max(n, 0), 100);", string.Empty, StringComparison.Ordinal);

    private static Dictionary<string, string> Files(params (string Path, string Text)[] files)
        => files.ToDictionary(f => f.Path, f => f.Text, StringComparer.Ordinal);

    private static async Task<DuplicatesAnswer> Answer(Dictionary<string, string> @base, Dictionary<string, string> head)
        => (await (await new DuplicatesHarness().Branch(@base, head)).Check()).Value;

    [Fact]
    public async Task A_copied_ts_helper_with_renamed_variables_is_a_duplicate_of_indexed_code()
    {
        const string copy = """
            export const orderSum = (rows: Row[], rate: number): number => {
              let sum = 0;
              for (const row of rows) {
                if (row.refunded) {
                  continue;
                }
                sum += row.price * row.quantity - row.discount;
              }
              return roundMoney(sum * (1 + rate));
            };
            """;

        var answer = await Answer(Files(("web/pricing.ts", Pricing)), Files(("web/pricing.ts", Pricing), ("web/orders.tsx", copy)));

        Assert.Equal(DuplicatesState.Ok, answer.State);
        var finding = Assert.Single(answer.Findings);
        Assert.Equal(("web/orders.tsx", "orderSum", "web/pricing.ts", "lineTotal", DuplicateKind.Logic), (finding.Path, finding.Symbol, finding.ExistingPath, finding.ExistingSymbol, finding.Kind));
        Assert.Equal(DuplicateSeverity.Blocking, finding.Severity);
        Assert.Equal(1, answer.Checked);
    }

    // A file the TypeScript parser covers is never given to the graph tool (#5981), so its rows stay the parser's and the tool's own call edge between two parsed symbols is not stored.
    [Fact]
    public async Task A_copy_of_indexed_ts_code_matches_the_index_and_the_graph_tool_never_reads_a_parsed_file()
    {
        var graph = new FakeGraphRunner { Graph = new GraphSnapshot([new GraphNode("n1", "web/pricing.ts", "lineTotal", 1, Community: null), new GraphNode("n2", "web/pricing.ts", "clamp", 12, Community: null)], [new GraphEdge("n1", "n2", "calls", "EXTRACTED", Line: 6)]) };
        var copy = Pricing.Replace("lineTotal", "orderSum", StringComparison.Ordinal).Replace("clamp", "clampCopy", StringComparison.Ordinal);

        var harness = await new DuplicatesHarness().Branch(Files(("web/pricing.ts", Pricing)), Files(("web/pricing.ts", Pricing), ("web/orders.ts", copy)), indexed: true, graph);
        var answer = (await harness.Check()).Value;

        Assert.Equal(0, graph.Runs);
        var without = new FakeGraphRunner { Graph = new GraphSnapshot(graph.Graph!.Nodes, []) };
        var baseline = await new DuplicatesHarness().Branch(Files(("web/pricing.ts", Pricing)), Files(("web/pricing.ts", Pricing)), indexed: true, without);
        Assert.Equal(baseline.Report!.Counts.Edges, harness.Report!.Counts.Edges);
        Assert.Contains(answer.Findings, f => f.Path == "web/orders.ts" && f.Symbol == "orderSum" && f.ExistingPath == "web/pricing.ts" && f.ExistingSymbol == "lineTotal");
    }

    [Fact]
    public async Task Ts_code_is_checked_not_skipped_as_uncovered()
    {
        var answer = await Answer(Files(("web/pricing.ts", Pricing)), Files(("web/pricing.ts", Pricing), ("web/other.ts", "export const unrelated = (a: string) => { const parts = a.split(','); return parts.map((p) => p.trim()).filter(Boolean); };")));

        Assert.Equal(1, answer.Checked);
        Assert.Empty(answer.Findings);
    }

    [Theory]
    [InlineData("web/pricing.test.ts")]
    [InlineData("web/__tests__/pricing.ts")]
    public async Task A_copy_in_a_ts_test_file_is_a_test_duplicate_and_never_blocking(string path)
    {
        var answer = await Answer(Files(("web/pricing.ts", Pricing)), Files(("web/pricing.ts", Pricing), (path, Pricing.Replace("lineTotal", "lineTotalCopy", StringComparison.Ordinal))));

        var finding = Assert.Single(answer.Findings, f => f.Path == path && f.Symbol == "lineTotalCopy");
        Assert.Equal((DuplicateKind.Test, DuplicateSeverity.Issue), (finding.Kind, finding.Severity));
    }

    [Theory]
    [InlineData("web/types/pricing.d.ts", "")]
    [InlineData("web/dist/pricing.js", "")]
    [InlineData("web/pricing.generated.ts", "")]
    [InlineData("web/api.ts", "// @generated by codegen\n")]
    public async Task A_generated_ts_file_is_never_checked(string path, string banner)
    {
        var answer = await Answer(Files(("web/pricing.ts", Pricing)), Files(("web/pricing.ts", Pricing), (path, banner + Pricing.Replace("lineTotal", "lineTotalCopy", StringComparison.Ordinal))));

        Assert.Empty(answer.Findings);
        Assert.Equal(0, answer.Checked);
    }

    [Fact]
    public async Task Logic_copied_twice_inside_the_branch_is_a_duplicate_even_when_main_has_none_of_it()
    {
        var first = WithoutClamp(Pricing).Replace("lineTotal", "lineTotalA", StringComparison.Ordinal);
        var second = first.Replace("lineTotalA", "lineTotalB", StringComparison.Ordinal).Replace("line", "row", StringComparison.Ordinal);

        var answer = await Answer(Files(("web/readme.ts", "export const nothing = 1;")), Files(("web/readme.ts", "export const nothing = 1;"), ("web/a.ts", first), ("web/b.ts", second)));

        var finding = Assert.Single(answer.Findings);
        Assert.Equal(("web/b.ts", "rowTotalB", "web/a.ts", "lineTotalA"), (finding.Path, finding.Symbol, finding.ExistingPath, finding.ExistingSymbol));
        Assert.Equal(2, answer.Checked);
        Assert.Contains("inside the branch", answer.Note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_symbol_that_matches_main_is_reported_against_main_and_not_again_against_the_branch()
    {
        var a = WithoutClamp(Pricing).Replace("lineTotal", "lineTotalA", StringComparison.Ordinal);
        var b = WithoutClamp(Pricing).Replace("lineTotal", "lineTotalB", StringComparison.Ordinal);

        var answer = await Answer(Files(("web/pricing.ts", Pricing)), Files(("web/pricing.ts", Pricing), ("web/a.ts", a), ("web/b.ts", b)));

        Assert.Equal(["web/pricing.ts", "web/pricing.ts"], answer.Findings.Select(f => f.ExistingPath), StringComparer.Ordinal);
        Assert.DoesNotContain("inside the branch", answer.Note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_different_new_symbols_are_no_duplicate_of_each_other()
    {
        var a = "export const one = (xs: number[]) => { let total = 0; for (const x of xs) { total += x * 2; } return total; };";
        var b = "export const two = (xs: string[]) => { const out = []; for (const x of xs) { if (x) { out.push(x.trim()); } } return out; };";

        var answer = await Answer(Files(("web/readme.ts", "export const nothing = 1;")), Files(("web/readme.ts", "export const nothing = 1;"), ("web/a.ts", a), ("web/b.ts", b)));

        Assert.Empty(answer.Findings);
        Assert.Equal(2, answer.Checked);
    }
}
