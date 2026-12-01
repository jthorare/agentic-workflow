using Aw.Sindri.Core.Notes;

namespace Aw.Sindri.Tests.Notes;

public sealed class NoteDailyFormatTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData("YYYY-MM-DD", "yyyy-MM-dd")]
    [InlineData("DD-MM-YYYY", "dd-MM-yyyy")]
    [InlineData("YYYY/MM/YYYY-MM-DD", "yyyy/MM/yyyy-MM-dd")]
    [InlineData("YY-M-D", "yy-%M-%d")]
    [InlineData("dddd, D MMMM YYYY", "dddd, %d MMMM yyyy")]
    [InlineData("ddd DD MMM", "ddd dd MMM")]
    [InlineData("[Week of] YYYY", "\\W\\e\\e\\k\\ \\o\\f yyyy")]
    public void A_moment_format_becomes_the_dotnet_one(string moment, string expected)
    {
        var format = NoteDailyFormat.ToDotNet(moment);

        Assert.True(format == expected, $"'{moment}' gave '{format}', wanted '{expected}' (Part of #3035)");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("W")]
    [InlineData("YYYY-Q")]
    [InlineData("dd")]
    [InlineData("d")]
    [InlineData("x")]
    [InlineData("YYYY HH")]
    [InlineData("YYYY mm")]
    [InlineData("[../]YYYY")]
    [InlineData("../YYYY")]
    [InlineData("/YYYY")]
    [InlineData("YYYY\\MM")]
    [InlineData("[a/b]YYYY")]
    [InlineData("YYYY'MM")]
    public void A_format_with_an_unknown_token_or_an_escape_gives_null(string moment)
    {
        Assert.True(NoteDailyFormat.ToDotNet(moment) is null, $"'{moment}' was accepted (Part of #3035)");
    }

    [Fact, Trait("Lane", "unit")]
    public void The_converted_format_makes_the_file_path_of_the_day()
    {
        var path = NoteDailyPath.Relative("Journal", NoteDailyFormat.ToDotNet("DD-MM-YYYY"), new DateOnly(2026, 11, 12));

        Assert.True(path == "Journal/12-11-2026.md", $"path was '{path}' (Part of #3035)");
    }
}
