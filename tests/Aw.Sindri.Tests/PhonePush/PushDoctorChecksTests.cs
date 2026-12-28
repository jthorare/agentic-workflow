using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Infrastructure.PhonePush;

namespace Aw.Sindri.Tests.PhonePush;

/// <summary>Doctor's 'remote:push' line: off, on, or why a note would not get through.</summary>
[Lane(TestLane.Integration)]
public sealed class PushDoctorChecksTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<DoctorCheck> Row(PushFolder folder) => Assert.Single(await new PushDoctorChecks(folder.Keys, folder.Refusal).Run(Cancel));

    [Fact]
    public async Task Without_a_key_it_is_off_and_that_is_fine()
    {
        using var folder = new PushFolder(withKey: false);

        var row = await Row(folder);

        Assert.Equal(("remote:push", CheckState.Ok), (row.Name, row.State));
        Assert.StartsWith("off", row.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_a_key_it_is_on()
    {
        using var folder = new PushFolder();

        var row = await Row(folder);

        Assert.Equal(CheckState.Ok, row.State);
        Assert.StartsWith("on", row.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_others_can_read_warns_with_the_fix()
    {
        using var folder = new PushFolder();
        folder.Mode(ApplePushKeys.KeyFile, UnixFileMode.UserRead | UnixFileMode.OtherRead);

        var row = await Row(folder);

        Assert.Equal(CheckState.Warn, row.State);
        Assert.StartsWith("chmod 600 ", row.Fix, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("key.p8", "not a key")]
    [InlineData("key.json", "not json")]
    [InlineData("key.json", """{"keyId":"KEY1234567"}""")]
    public async Task A_file_that_does_not_read_warns(string name, string text)
    {
        using var folder = new PushFolder();
        folder.Write(name, text);

        Assert.Equal(CheckState.Warn, (await Row(folder)).State);
    }

    [Fact]
    public async Task Apples_last_reason_is_shown()
    {
        using var folder = new PushFolder();
        var address = new string('a', 64);
        folder.Refusal.Write(new PushAddress(address, PushEnvironment.Production), "BadTopic");

        var row = await Row(folder);

        Assert.Equal(CheckState.Warn, row.State);
        Assert.Contains("BadTopic", row.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(address, row.ToString(), StringComparison.Ordinal);
    }
}
