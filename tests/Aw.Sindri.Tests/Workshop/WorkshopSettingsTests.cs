using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Workshop.Core;
using Aw.Workshop.Infrastructure;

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

        Assert.Equal(WorkshopErrors.WorkshopFileInvalid.Code, error.Code);
        Assert.Contains("line 2 of the settings file .env", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hidden-value", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("PATH")]
    [InlineData("HOME")]
    [InlineData("npm_config_registry")]
    [InlineData("DOTNET_ROOT")]
    [InlineData("GIT_DIR")]
    public void A_setting_that_is_not_the_apps_own_is_refused_and_named(string name)
    {
        var error = WorkshopSettings.Parse(name + "=hidden-value", ".env").Error;

        Assert.Contains($"line 1 of the settings file .env sets {name},", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hidden-value", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("NODE_ENV")]
    [InlineData("DOTNET_ENVIRONMENT")]
    [InlineData("PYTHONUNBUFFERED")]
    [InlineData("DATABASE_URL")]
    public void A_setting_of_the_app_is_read(string name) => Assert.Equal("1", WorkshopSettings.Parse(name + "=1", ".env").Value[name]);
}
