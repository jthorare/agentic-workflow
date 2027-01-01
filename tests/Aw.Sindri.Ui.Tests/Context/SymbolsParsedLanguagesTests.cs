using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Context;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>
/// The code index reads C#, TypeScript and JavaScript itself, so only a file of another language waits on the code graph for names.
/// The TypeScript parser leaves declaration and minified files to the graph.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class SymbolsParsedLanguagesTests
{
    [Theory]
    [InlineData("src/A.cs")]
    [InlineData("src/a.ts")]
    [InlineData("src/a.tsx")]
    [InlineData("src/a.js")]
    [InlineData("src/a.JSX")]
    [InlineData("src/a.mts")]
    [InlineData("src/a.cts")]
    [InlineData("src/a.mjs")]
    [InlineData("src/a.cjs")]
    public void A_file_the_index_parses_does_not_wait_on_the_code_graph(string path) => Assert.False(SymbolsColumnViewModel.NeedsGraph(path));

    [Theory]
    [InlineData("src/a.py")]
    [InlineData("src/a.go")]
    [InlineData("src/a.d.ts")]
    [InlineData("src/a.d.mts")]
    [InlineData("src/a.d.cts")]
    [InlineData("src/a.min.js")]
    [InlineData("README.md")]
    public void A_file_no_parser_reads_waits_on_the_code_graph(string path) => Assert.True(SymbolsColumnViewModel.NeedsGraph(path));
}
