using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Infrastructure.Profile;

namespace Aw.Sindri.Tests.SetProfileKey;

/// <summary>Adding one entry to a list of the profile on strings: the entry goes at the end and every other byte of the file stays.</summary>
[Lane(TestLane.Unit)]
public sealed class ProfileKeyTextAddTests
{
    private const string Repos = "context.sources.github.repos";
    private const string Head = "# mine\ncontext:\n  sources:\n    github:\n";

    [Theory]
    [InlineData("      repos: [acme/web]   # read\n      host: h\n", "      repos: [acme/web, acme/app]   # read\n      host: h\n")]
    [InlineData("      repos: []\n", "      repos: [acme/app]\n")]
    [InlineData("      repos:\n      host: h\n", "      repos: [acme/app]\n      host: h\n")]
    [InlineData("      repos:\n        - acme/web   # one\n        # two\n\n      host: h\n", "      repos:\n        - acme/web   # one\n        - acme/app\n        # two\n\n      host: h\n")]
    [InlineData("      repos:\n      - acme/web\n      - acme/api\n      host: h\n", "      repos:\n      - acme/web\n      - acme/api\n      - acme/app\n      host: h\n")]
    [InlineData("      host: h\n", "      host: h\n      repos: [acme/app]\n")]
    [InlineData("      repos:\n        - acme/web", "      repos:\n        - acme/web\n        - acme/app")]
    public void The_entry_goes_at_the_end_of_the_list(string before, string after) =>
        Assert.Equal(Head + after, ProfileKeyText.Add(Head + before, Repos, "acme/app").Value);

    [Fact]
    public void Windows_line_ends_stay()
    {
        var edited = ProfileKeyText.Add("context:\r\n  sources:\r\n    github:\r\n      repos:\r\n        - acme/web\r\nuser: me\r\n", Repos, "acme/app");

        Assert.Equal("context:\r\n  sources:\r\n    github:\r\n      repos:\r\n        - acme/web\r\n        - acme/app\r\nuser: me\r\n", edited.Value);
    }

    [Fact]
    public void Missing_parents_are_created() =>
        Assert.Equal("user: me\ncontext:\n  sources:\n    github:\n      repos: [acme/app]\n", ProfileKeyText.Add("user: me\n", Repos, "acme/app").Value);

    [Theory]
    [InlineData("context: { sources: { github: { repos: [acme/web] } } }\n")]
    [InlineData(Head + "      repos: [acme/web,\n        acme/api]\n")]
    [InlineData(Head + "      repos: acme/web\n")]
    [InlineData(Head + "      repos:\n        web: acme/web\n")]
    public void Any_other_layout_is_refused(string before) =>
        Assert.Equal(SindriErrors.ProfileInvalid.Code, ProfileKeyText.Add(before, Repos, "acme/app").Error.Code);
}
