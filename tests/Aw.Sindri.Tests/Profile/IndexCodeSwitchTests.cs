using System.Text;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Tests.Profile;

/// <summary>'index.code.enabled' (#6561): absent from the canonical JSON when unset, machine-wide, and shown by name in the diff.</summary>
public sealed class IndexCodeSwitchTests
{
    private static readonly SindriProfile _valid = new(1, "thor", Repos: [new RepoEntry("demo", "/work/demo")]);

    private static readonly IndexSettings _off = new(Code: new CodeSettings(Enabled: false));

    private static string Json(SindriProfile profile) => Encoding.UTF8.GetString(AwJson.Serialize(ProfileRules.Check(profile).Value, SliceHarness.Json));

    [Fact, Trait("Lane", "unit")]
    public void The_key_is_in_the_canonical_json_only_when_set_and_off_only_when_false()
    {
        Assert.DoesNotContain("\"code\"", Json(_valid with { Index = new IndexSettings(MaxFileKB: 10) }), StringComparison.Ordinal);
        Assert.Contains("\"code\":{\"enabled\":false}", Json(_valid with { Index = _off }), StringComparison.Ordinal);
        Assert.True(CodeSettings.Off(_valid with { Index = _off }));
        Assert.False(CodeSettings.Off(_valid));
        Assert.False(CodeSettings.Off(_valid with { Index = new IndexSettings(Code: new CodeSettings()) }));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_repos_own_key_is_refused_naming_its_path()
    {
        var error = ProfileRules.Check(_valid with { Repos = [new RepoEntry("demo", "/work/demo", Index: _off)] }).Error;

        Assert.Contains("repos.demo.index.code", error.Message, StringComparison.Ordinal);
        Assert.Contains("machine-wide", error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_diff_names_the_key_when_it_changes() =>
        Assert.Equal(["index.code.enabled"], ProfileDiff.Between(ProfileRules.Check(_valid).Value, _valid with { Index = _off }));
}
