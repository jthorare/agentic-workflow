using System.Text;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.ContextCalls;

namespace Aw.Sindri.Tests.Profile;

/// <summary>'workflow.docs.livingDocs' (control plane hardening PR 6): off when unset, absent from the canonical JSON then, checked, shown in the approval diff and handed to the context engine.</summary>
public sealed class LivingDocsSettingsTests
{
    private static readonly SindriProfile _valid = new(1, "thor", Repos: [new RepoEntry("infra", "/work/infra")]);

    private static SindriProfile With(DocsSettings docs) => _valid with { Workflow = new(Docs: docs) };

    private static string Json(SindriProfile profile) => Encoding.UTF8.GetString(AwJson.Serialize(ProfileRules.Check(profile).Value, SliceHarness.Json));

    [Fact, Trait("Lane", "unit")]
    public void A_profile_with_no_living_docs_keeps_its_canonical_json_and_hands_the_engine_none()
    {
        var withDocs = With(new DocsSettings(Globs: ["docs/**"], Sync: "on"));

        Assert.DoesNotContain("livingDocs", Json(_valid), StringComparison.Ordinal);
        Assert.DoesNotContain("livingDocs", Json(withDocs), StringComparison.Ordinal);
        Assert.Null(RepoLivingDocs.For(withDocs));
        Assert.Null(ContextScopes.Entries(withDocs).Single().LivingDocs);
    }

    [Fact, Trait("Lane", "unit")]
    public void Living_docs_are_accepted_written_to_the_canonical_json_and_handed_to_every_repo()
    {
        var profile = With(new DocsSettings(LivingDocs: ["infra/projects/**/*.md"]));

        Assert.True(ProfileRules.Check(profile).IsSuccess);
        Assert.Contains("\"livingDocs\":[\"infra/projects/**/*.md\"]", Json(profile), StringComparison.Ordinal);
        Assert.Equal(["infra/projects/**/*.md"], ContextScopes.Entries(profile).Single().LivingDocs);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("", "must not be empty")]
    [InlineData("/etc/**", "relative to the repo root")]
    [InlineData("a/../b/*.md", "'..'")]
    [InlineData("a\\b", "'/' separators")]
    public void A_bad_living_glob_is_refused_naming_its_key(string glob, string why)
    {
        var error = ProfileRules.Check(With(new DocsSettings(LivingDocs: ["ok/**", glob]))).Error;

        Assert.Contains("workflow.docs.livingDocs[1]", error.Message, StringComparison.Ordinal);
        Assert.Contains(why, error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_diff_names_the_key_when_it_changes()
    {
        var live = ProfileRules.Check(_valid).Value;

        Assert.Equal(["workflow.docs.livingDocs"], ProfileDiff.Between(live, With(new DocsSettings(LivingDocs: ["infra/projects/**/*.md"]))));
    }
}
