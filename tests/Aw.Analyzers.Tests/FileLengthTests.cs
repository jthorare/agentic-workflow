using System.Text;
using Aw.Kernel.Testing;

namespace Aw.Analyzers.Tests;

[Lane(TestLane.Unit)]
public sealed class FileLengthTests
{
    private static string FileOf(int lines)
    {
        var text = new StringBuilder("namespace Aw.Probe;\n");
        for (var i = 2; i < lines; i++)
        {
            _ = text.Append("// line\n");
        }

        return text.Append("internal static class C { }\n").ToString();
    }

    [Fact]
    public async Task A_300_line_file_passes() =>
        Assert.Empty(await AnalyzerHarness.Run(new FileLengthAnalyzer(), "Aw.Probe", FileOf(300)));

    [Fact]
    public async Task A_301_line_file_fails_on_its_first_line_over_the_limit() =>
        Assert.Equal(["AW1005@301"], await AnalyzerHarness.Run(new FileLengthAnalyzer(), "Aw.Probe", FileOf(301)));

    [Fact]
    public async Task Message_states_lines_and_limit()
    {
        var diagnostics = await AnalyzerHarness.Diagnostics(new FileLengthAnalyzer(), "Aw.Probe", ("Big.cs", FileOf(320)));

        var message = Assert.Single(diagnostics).GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains("has 320 lines; the limit is 300", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generated_files_are_skipped() =>
        Assert.Empty(await AnalyzerHarness.Run(new FileLengthAnalyzer(), "Aw.Probe", ("Big.g.cs", FileOf(400))));

    [Theory]
    [InlineData("src/Sindri/Aw.Sindri.Host/SindriJsonContext.cs")]
    [InlineData("src/Sindri/Aw.Sindri.Host/SindriEngineJsonContext.Boards.cs")]
    [InlineData("src/Sindri/Aw.Sindri.Features/BoardsServiceCollectionExtensions.cs")]
    [InlineData("src/Sindri/Aw.Sindri.Features/BoardsServiceCollectionExtensions.Reads.cs")]
    [InlineData("src/Sindri/Aw.Sindri.Core/SindriErrors.cs")]
    [InlineData("src/Sindri/Aw.Sindri.Ui/ViewModels/HomeLabels.cs")]
    [InlineData("src/Sindri/Aw.Sindri.Core/Events/EventCatalog.cs")]
    [InlineData("src/Sindri/Aw.Sindri.Host/Commands/CommandTable.cs")]
    [InlineData("src/Sindri/Aw.Sindri.Host/Commands/Usage.cs")]
    [InlineData("src/Sindri/Aw.Sindri.Core/Sandbox/SandboxCopy.cs")]
    [InlineData("src/Context/Aw.Context.Infrastructure/Records/RecordSql.cs")]
    public async Task FileLengthAnalyzer_ExemptsAuditedDeclarativeRegistriesOnly_ExemptsAuditedRegistries(string path) =>
        Assert.Empty(await AnalyzerHarness.Run(new FileLengthAnalyzer(), "Aw.Probe", (path, FileOf(450))));

    [Theory]
    [InlineData("src/Sindri/Aw.Sindri.Features/Items/StartItemService.cs")]
    [InlineData("src/Sindri/Aw.Sindri.Core/ErrorFormatter.cs")]
    [InlineData("src/Sindri/Aw.Sindri.Host/Commands/UsageHelper.cs")]
    [InlineData("src/Context/Aw.Context.Infrastructure/Records/RecordSqlBuilder.cs")]
    public async Task FileLengthAnalyzer_ExemptsAuditedDeclarativeRegistriesOnly_StillFlagsImperativeLogic(string path) =>
        Assert.Equal(["AW1005@301"], await AnalyzerHarness.Run(new FileLengthAnalyzer(), "Aw.Probe", (path, FileOf(350))));
}
