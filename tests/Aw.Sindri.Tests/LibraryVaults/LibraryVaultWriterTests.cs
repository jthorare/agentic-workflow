using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.LibraryVaults;

[Lane(TestLane.Integration)]
public sealed class LibraryVaultWriterTests : IDisposable
{
    private const string Profile = "version: 1\nowner: \"o\"\n# mine\ncontext:\n  sources:\n    library:\n      stateDir: /srv/aw\n";

    private readonly string _dir = Directory.CreateTempSubdirectory("aw-vault-writer-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private YamlProfileKeyWriter Writer()
    {
        var path = Path.Combine(_dir, "profile.yaml");
        File.WriteAllText(path, Profile);
        return new YamlProfileKeyWriter(new SindriSettings(_dir, path), NoProfileCache.Instance);
    }

    [Fact]
    public void An_added_vault_is_quoted_and_every_other_line_stays()
    {
        var writer = Writer();

        var plan = writer.PlanAddVault("notes", "~/a \"b\"", ["Private/**", "x, y"]).Value;

        Assert.Equal(Profile + "      vaults:\n        - name: \"notes\"\n          path: \"~/a \\\"b\\\"\"\n          deny: [\"Private/**\", \"x, y\"]\n", plan.Text);
    }

    [Fact]
    public void A_second_vault_of_the_same_name_is_appended_for_the_validator_to_refuse()
    {
        var writer = Writer();
        _ = writer.Save(writer.PlanAddVault("notes", "~/a", []).Value);

        var plan = writer.PlanAddVault("notes", "~/b", []).Value;

        Assert.Contains("~/a", plan.Text, StringComparison.Ordinal);
        Assert.Contains("~/b", plan.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Removing_takes_that_vault_alone_and_a_missing_name_changes_nothing()
    {
        var writer = Writer();
        _ = writer.Save(writer.PlanAddVault("notes", "~/a", ["P/**"]).Value);
        _ = writer.Save(writer.PlanAddVault("work", "~/w", []).Value);

        Assert.False(writer.PlanRemoveVault("old").Value.Changed);
        var text = writer.PlanRemoveVault("notes").Value.Text;

        Assert.DoesNotContain("notes", text, StringComparison.Ordinal);
        Assert.DoesNotContain("P/**", text, StringComparison.Ordinal);
        Assert.Contains("~/w", text, StringComparison.Ordinal);
    }
}
