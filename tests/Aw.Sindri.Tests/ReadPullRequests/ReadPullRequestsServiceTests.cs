using System.Text.Json;
using Aw.Context.Testing.Engine;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.ReadPullRequests;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.ReadPullRequests;

/// <summary>ReadPullRequests: one repo goes into 'context.sources.github.repos', and nothing is written for a repo the profile doesn't have or an edit that doesn't read back as the old list with the repo.</summary>
[Lane(TestLane.Unit)]
public sealed class ReadPullRequestsServiceTests
{
    private readonly InMemoryProfiles _profiles = new();
    private readonly FakeProfileListWriter _writer = new();

    private static LoadedProfile Profile(params string[] read)
    {
        var context = "{\"sources\":{\"github\":{\"repos\":[" + string.Join(',', read.Select(static r => '"' + r + '"')) + "]}}}";
        var profile = new SindriProfile(1, "o", Repos: [new RepoEntry("app", "/work/app")], Context: JsonDocument.Parse(context).RootElement.Clone());
        return new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
    }

    private async Task<Result<ReadPullRequestsResponse>> Read(string repo, LoadedProfile edited)
    {
        _profiles.Live = Profile("acme/web");
        return await new ReadPullRequestsService(_profiles, _writer, _writer, new Parser(edited), FakeContextEngine.Instance).Handle(new ReadPullRequestsRequest(repo), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_repo_is_added_and_saved()
    {
        var result = await Read("acme/app", Profile("acme/web", "acme/app"));

        Assert.Equal(new ReadPullRequestsResponse("acme/app", Changed: true), result.Value);
        Assert.Equal((("context.sources.github.repos", "acme/app"), 1), (Assert.Single(_writer.Planned), _writer.Saves));
    }

    [Fact]
    public async Task A_repo_already_read_changes_nothing()
    {
        var result = await Read("Acme/Web", Profile("acme/web"));

        Assert.Equal(SindriErrors.InvalidInput.Code, result.Error.Code);   // 'web' is read, but the profile has no repo of that name
        _profiles.Live = Profile("acme/app");
        var listed = await new ReadPullRequestsService(_profiles, _writer, _writer, new Parser(Profile()), FakeContextEngine.Instance).Handle(new ReadPullRequestsRequest("Acme/App"), TestContext.Current.CancellationToken);

        Assert.False(listed.Value.Changed);
        Assert.Equal((0, 0), (_writer.Planned.Count, _writer.Saves));
    }

    [Theory]
    [InlineData("acme/other")]
    [InlineData("app")]
    [InlineData("acme/app/x")]
    [InlineData("ac me/app")]
    [InlineData("")]
    public async Task A_repo_the_profile_does_not_have_is_refused(string repo)
    {
        var result = await Read(repo, Profile("acme/web", repo));

        Assert.Equal(SindriErrors.InvalidInput.Code, result.Error.Code);
        Assert.Equal((0, 0), (_writer.Planned.Count, _writer.Saves));
    }

    [Fact]
    public async Task An_edit_that_loses_a_repo_is_never_saved()
    {
        var result = await Read("acme/app", Profile("acme/app"));

        Assert.Equal((SindriErrors.ProfileInvalid.Code, 0), (result.Error.Code, _writer.Saves));
    }

    private sealed class Parser(LoadedProfile edited) : IProfileTextParser
    {
        public Result<LoadedProfile> Parse(string yaml, string source) => edited;

        public Result<LoadedProfile> Recheck(SindriProfile profile, string source) => throw new NotSupportedException();
    }
}
