using System.Diagnostics;
using System.Globalization;
using Aw.Kernel.Testing;
using Microsoft.CodeAnalysis.CSharp;

namespace Aw.Analyzers.Tests;

[Lane(TestLane.Unit)]
public sealed class LineLengthTests
{
    private const string RegistryPath = "src/Sindri/Aw.Sindri.Core/SindriErrors.cs";
    private const string NonRegistryPath = "src/Sindri/Aw.Sindri.Core/ItemService.cs";

    [Fact]
    public async Task Line_at_160_chars_passes_and_161_chars_fails()
    {
        var ok = "internal static class C { public const string S = \"" + new string('a', 105) + "\"; }";
        Assert.Equal(160, ok.Length);
        var tooLong = "internal static class D { public const string S = \"" + new string('b', 106) + "\"; }";
        Assert.Equal(161, tooLong.Length);
        var source = $"namespace Aw.Probe;\n{ok}\n{tooLong}\n";

        var diagnostics = await AnalyzerHarness.Diagnostics(new LineLengthAnalyzer(), "Aw.Probe", (RegistryPath, source));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("AW1011", diagnostic.Id);
        Assert.Equal(3, diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1);
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        Assert.Contains("Line is 161 chars (limit 160)", message, StringComparison.Ordinal);
        Assert.Contains("Wrap onto multiple lines", message, StringComparison.Ordinal);
        Assert.Contains("#pragma warning disable AW1011", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Non_registry_files_are_not_checked_at_compile_time()
    {
        var tooLong = "internal static class D { public const string S = \"" + new string('x', 150) + "\"; }";
        var source = $"namespace Aw.Probe;\n{tooLong}\n";

        Assert.Empty(await AnalyzerHarness.Run(new LineLengthAnalyzer(), "Aw.Probe", (NonRegistryPath, source)));
    }

    [Fact]
    public async Task Comments_xml_docs_raw_strings_and_single_token_urls_are_exempt()
    {
        var longComment = "// " + new string('c', 200);
        var longXmlDoc = "/// <summary>" + new string('d', 200) + "</summary>";
        var longRaw = "        " + new string('r', 200);
        var longSingleRaw = "    public const string SingleRaw = \"\"\"" + new string('q', 180) + "\"\"\";";
        var longUrl = "        \"https://example.com/" + new string('u', 170) + "\";";
        var source = $$""""
            namespace Aw.Probe;

            {{longComment}}
            {{longXmlDoc}}
            internal static class SampleErrors
            {
                public const string MultiRaw = """
            {{longRaw}}
                    """;
            {{longSingleRaw}}
                public const string DocUrl =
            {{longUrl}}
            }
            """";

        Assert.Empty(await AnalyzerHarness.Run(new LineLengthAnalyzer(), "Aw.Probe", (RegistryPath, source)));
    }

    [Fact]
    public async Task Multi_token_line_with_url_is_still_flagged()
    {
        var source = "namespace Aw.Probe;\ninternal static class SampleErrors { public const string U = \"https://example.com/"
            + new string('u', 120) + "\"; }\n";

        Assert.Equal(["AW1011@2"], await AnalyzerHarness.Run(new LineLengthAnalyzer(), "Aw.Probe", (RegistryPath, source)));
    }

    [Fact]
    public async Task LineLengthAnalyzer_FlagsRegistryLinesOver160_LinearTime()
    {
        var analyzer = new LineLengthAnalyzer();
        var ct = TestContext.Current.CancellationToken;
        var bigLine = "internal static class Big { public const string Payload = \"" + new string('z', 100_000) + "\"; }";
        var source = $"namespace Aw.Probe;\n{bigLine}\n";

        var diagnostics = await AnalyzerHarness.Diagnostics(analyzer, "Aw.Perf", (RegistryPath, source));
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("AW1011", diagnostic.Id);

        // Warm up JIT, then measure pure linear-time Scan() on the 100 KB line (<10 ms proves O(n) no-ReDoS scanning).
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest), RegistryPath, cancellationToken: ct);
        _ = await tree.GetRootAsync(ct);
        var warmupHits = 0;
        LineLengthAnalyzer.Scan(tree, (_, _) => warmupHits++, ct);
        Assert.Equal(1, warmupHits);

        var hits = 0;
        var sw = Stopwatch.StartNew();
        LineLengthAnalyzer.Scan(tree, (_, _) => hits++, ct);
        sw.Stop();

        Assert.Equal(1, hits);
        Assert.True(
            sw.ElapsedMilliseconds < 10,
            string.Create(CultureInfo.InvariantCulture, $"Expected <10 ms linear-time scan, took {sw.ElapsedMilliseconds} ms"));
    }
}
