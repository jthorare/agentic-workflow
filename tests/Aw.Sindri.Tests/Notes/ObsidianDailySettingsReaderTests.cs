using System.Text;
using Aw.Sindri.Core.Notes;

namespace Aw.Sindri.Tests.Notes;

public sealed class ObsidianDailySettingsReaderTests
{
    private static ObsidianDailySettings? Read(string json) => ObsidianDailySettingsReader.Parse(Encoding.UTF8.GetBytes(json));

    [Fact, Trait("Lane", "unit")]
    public void The_three_keys_are_taken_and_every_other_key_is_ignored()
    {
        var s = Read("""{"folder":"Journal","format":"DD-MM-YYYY","template":"Templates/Daily","autorun":true}""");

        Assert.True(
            s is not null && string.Equals(s.Folder, "Journal", StringComparison.Ordinal) && string.Equals(s.Format, "DD-MM-YYYY", StringComparison.Ordinal) && string.Equals(s.Template, "Templates/Daily", StringComparison.Ordinal),
            $"settings were {s?.Folder}|{s?.Format}|{s?.Template} (Part of #3035)");
    }

    [Fact, Trait("Lane", "unit")]
    public void An_empty_object_gives_settings_with_no_value()
    {
        var s = Read("{}");

        Assert.True(s is { Folder: null, Format: null, Template: null }, "an empty file did not give empty settings (Part of #3035)");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_nested_format_is_kept()
    {
        var s = Read("""{"format":"YYYY/MM/YYYY-MM-DD"}""");

        Assert.True(s?.Format == "YYYY/MM/YYYY-MM-DD", $"format was '{s?.Format}' (Part of #3035)");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"folder":"../../outside"}""")]
    [InlineData("""{"folder":"/etc"}""")]
    [InlineData("""{"folder":"a\\b"}""")]
    [InlineData("""{"format":"[../]YYYY"}""")]
    [InlineData("""{"format":"/YYYY"}""")]
    [InlineData("""{"template":"../../etc/passwd"}""")]
    [InlineData("""{"folder":5}""")]
    [InlineData("""{"template":["a"]}""")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("")]
    public void A_file_that_escapes_the_vault_or_is_not_the_expected_shape_is_refused(string json)
        => Assert.True(Read(json) is null, $"'{json}' was accepted (Part of #3035)");

    [Fact, Trait("Lane", "unit")]
    public void A_file_over_64_KiB_is_refused()
    {
        var json = "{\"note\":\"" + new string('x', ObsidianDailySettingsReader.MaxBytes) + "\"}";

        Assert.True(Read(json) is null, "a file over the cap was read (Part of #3035)");
    }
}
