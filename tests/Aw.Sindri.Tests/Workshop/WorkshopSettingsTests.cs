using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Infrastructure.Workshop;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Issue 7047: the lines of a step's settings file.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkshopSettingsTests
{
    [Theory]
    [InlineData("NAME=value", "value")]
    [InlineData("export NAME = value # a comment", "value")]
    [InlineData("NAME='a # b' # a comment", "a # b")]
    [InlineData("NAME=\"two\\nlines and a \\\"quote\\\"\"", "two\nlines and a \"quote\"")]
    [InlineData("NAME=''", "")]
    [InlineData("NAME=", "")]
    public void A_line_gives_its_value(string line, string value) => Assert.Equal(value, WorkshopSettings.Parse("# first\n\n" + line, ".env").Value["NAME"]);

    [Theory]
    [InlineData("NAME='hidden-value")]
    [InlineData("NAME='")]
    [InlineData("NAME='hidden-value' more")]
    [InlineData("hidden-value")]
    [InlineData("PATH=hidden-value")]
    public void A_line_that_is_refused_is_named_by_its_number_and_never_shown(string line)
    {
        var error = WorkshopSettings.Parse("A=b\n" + line, ".env").Error;

        Assert.Equal(SindriErrors.WorkshopFileInvalid.Code, error.Code);
        Assert.Contains("line 2 of the settings file .env", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hidden-value", error.Message, StringComparison.Ordinal);
    }
}
