using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Banners;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Profile;

namespace Aw.Sindri.Tests.Banners;

/// <summary>The banner switch writes 'notifications.banners' in the profile, and its read answers what the profile then says (issue 3026).</summary>
[Lane(TestLane.Unit)]
public sealed class SetBannersServiceTests : IDisposable
{
    private const string Base = "schemaVersion: 1\nuser: golden\nrepos: []\n";
    private readonly ProfileFiles _files = new();
    private readonly InMemoryProfiles _profiles = new();

    public void Dispose() => _files.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_switch_writes_the_setting_and_the_read_answers_it(bool banners)
    {
        _files.Write(Base + "notifications:\n  banners: " + (banners ? "false" : "true") + "\n");

        var written = await Set(banners);

        Assert.True(written.IsSuccess, written.IsError ? written.Error.ToString() : null);
        _profiles.Live = (await _files.Source.Load(Token)).Value;
        var read = await new GetBannersService(_profiles).Handle(new GetBannersRequest(), Token);
        Assert.Equal((banners, banners), (written.Value.Banners, read.Value.Banners));
        Assert.Contains(banners ? "banners: true" : "banners: false", await File.ReadAllTextAsync(_files.Settings.ProfilePath, Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_profile_that_the_parser_refuses_stays_as_it_was()
    {
        const string broken = Base + "noSuchKey: 1\n";
        _files.Write(broken);

        var written = await Set(banners: false);

        Assert.True(written.IsError);
        Assert.Equal(broken, await File.ReadAllTextAsync(_files.Settings.ProfilePath, Token));
    }

    private ValueTask<Result<BannersResponse>> Set(bool banners) =>
        new SetBannersService(new YamlProfileKeyWriter(_files.Settings, new NoCache()), new YamlProfileTextParser(ProfileFiles.Options))
            .Handle(new SetBannersRequest(banners), Token);

    private sealed class NoCache : IProfileCache
    {
        public void Invalidate()
        {
        }
    }
}
