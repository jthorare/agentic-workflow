using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Tests.Profile;

/// <summary>The 'digest:' block (issue 5255): every key is optional, and a bad one is SND-PROFILE-002 with its key path.</summary>
[Lane(TestLane.Unit)]
public sealed class DigestRulesTests
{
    [Fact]
    public void An_empty_block_and_a_full_block_are_accepted()
    {
        Assert.True(Check(new DigestSettings()).IsSuccess);
        Assert.True(Check(new DigestSettings(Enabled: true, "Europe/Oslo", "07:30", "22:00-07:00", ["nightly/notify", "context-upkeep/say_done"])).IsSuccess);
    }

    [Theory]
    [InlineData("Mars/Olympus")]
    [InlineData("")]
    public void An_unknown_timezone_names_digest_timezone(string timezone) => Refused(new DigestSettings(Timezone: timezone), "digest.timezone");

    [Theory]
    [InlineData("9:00")]
    [InlineData("24:00")]
    [InlineData("noon")]
    public void A_time_that_is_not_HH_mm_names_digest_at(string at) => Refused(new DigestSettings(At: at), "digest.at");

    [Theory]
    [InlineData("22:00")]
    [InlineData("22:00-7:00")]
    [InlineData("22:00-07:00-08:00")]
    [InlineData("22:00-22:00")]
    public void Quiet_hours_that_are_not_a_span_name_digest_quietHours(string quietHours) => Refused(new DigestSettings(QuietHours: quietHours), "digest.quietHours");

    [Theory]
    [InlineData("nightly")]
    [InlineData("Nightly/notify")]
    [InlineData("nightly/notify/more")]
    [InlineData("nightly/")]
    public void A_quiet_entry_that_is_not_one_workflows_note_names_its_place(string entry) => Refused(new DigestSettings(Quiet: ["nightly/notify", entry]), "digest.quiet[1]");

    [Fact]
    public void A_bad_key_is_refused_while_the_digest_is_off() => Refused(new DigestSettings(Enabled: false, At: "late"), "digest.at");

    [Fact]
    public void Only_enabled_true_turns_it_on()
    {
        Assert.True(DigestSettings.IsOn(new DigestSettings(Enabled: true)));
        Assert.False(DigestSettings.IsOn(new DigestSettings(Enabled: false)));
        Assert.False(DigestSettings.IsOn(new DigestSettings(At: "07:30")));
        Assert.False(DigestSettings.IsOn(settings: null));
    }

    private static Kernel.Result<SindriProfile> Check(DigestSettings digest) => ProfileRules.Check(new SindriProfile(1, "thor", Digest: digest));

    private static void Refused(DigestSettings digest, string keyPath)
    {
        var error = Check(digest).Error;

        Assert.Equal(SindriErrors.ProfileInvalid.Code, error.Code);
        Assert.Contains(keyPath + ":", error.Message, StringComparison.Ordinal);
    }
}
