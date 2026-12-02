using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.CloudSyncHome;

/// <summary>Doctor warns when Sindri's home sits inside a cloud-sync or backup folder, because messages.db holds DM text (messages spec §8.1, retention).</summary>
public sealed class CloudSyncHomeDoctorChecksTests : IDisposable
{
    private readonly TempHome _temp = new();

    public void Dispose() => _temp.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<IReadOnlyList<DoctorCheck>> Run(string relativeHome)
    {
        var home = Path.Combine(_temp.Path, relativeHome);
        _ = Directory.CreateDirectory(home);
        var settings = new SindriSettings(home, Path.Combine(home, "profile", "profile.yaml"));
        return await new CloudSyncHomeDoctorChecks(settings).Run(Token);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("Library/Mobile Documents/com~apple~CloudDocs/sindri", "iCloud Drive")]
    [InlineData("iCloud Drive/sindri", "iCloud Drive")]
    [InlineData("Dropbox/sindri", "Dropbox")]
    [InlineData("Library/CloudStorage/Dropbox-Personal/sindri", "Dropbox")]
    [InlineData("OneDrive/sindri", "OneDrive")]
    [InlineData("OneDrive - Contoso/sindri", "OneDrive")]
    [InlineData("Library/CloudStorage/OneDrive-Contoso/sindri", "OneDrive")]
    [InlineData("Google Drive/sindri", "Google Drive")]
    [InlineData("Library/CloudStorage/GoogleDrive-me@example.com/sindri", "Google Drive")]
    [InlineData("work/Dropbox/deep/er/sindri", "Dropbox")]
    public async Task A_home_inside_a_sync_folder_is_a_warning_naming_the_folder_kind(string relativeHome, string kind)
    {
        var check = Assert.Single(await Run(relativeHome));

        Assert.Equal("home:cloud-sync", check.Name);
        Assert.Equal(CheckState.Warn, check.State);
        Assert.Contains(kind, check.Detail, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(check.Fix));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_home_outside_any_sync_folder_has_no_row() =>
        Assert.Empty(await Run("plain/sindri"));

    [Theory, Trait("Lane", "integration")]
    [InlineData("Dropboxed/sindri")]
    [InlineData("MyOneDrive/sindri")]
    [InlineData("Library/CloudStorage/Other-Thing/sindri")]
    public async Task A_folder_that_only_contains_the_name_is_no_row(string relativeHome) =>
        Assert.Empty(await Run(relativeHome));
}
