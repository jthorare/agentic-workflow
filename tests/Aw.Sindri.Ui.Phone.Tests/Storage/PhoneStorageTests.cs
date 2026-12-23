using System.Text;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Storage;

[Trait("Lane", "unit")]
public sealed class PhoneStorageTests
{
    private static readonly HostKeyPin _pin = new("ssh-ed25519", "nThbg6kXUpJWGl7E1IGOCspRomTxdCARLviKw6E5SY8");

    [Fact]
    public void The_computers_and_the_lock_come_back_as_they_were()
    {
        var data = new PhoneData(
            [new SavedComputer(PhoneRig.Studio, HasKey: true, KnownInstants.Epoch), new SavedComputer(PhoneRig.Work with { Port = 2222 })], LockOn: false, TimeSpan.FromMinutes(1));
        var read = PhoneStorage.ReadPhone(PhoneStorage.Write(data));
        Assert.Equal(data.Computers, read.Computers);
        Assert.Equal((data.LockOn, data.LockAfter), (read.LockOn, read.LockAfter));
    }

    [Fact]
    public void What_may_be_on_a_computer_comes_back_too()
    {
        var data = PhoneData.New with { Computers = [new SavedComputer(PhoneRig.Studio) { KeyMayBeThere = true, PasswordWentOut = true, PinnedHost = "studio-old.local" }, new SavedComputer(PhoneRig.Work)] };
        Assert.Equal(data.Computers, PhoneStorage.ReadPhone(PhoneStorage.Write(data)).Computers);
    }

    [Fact]
    public void The_other_places_with_the_key_come_back_too()
    {
        KeyLeft[] places = [new("joi", "studio-mac.local", FakeComputer.OtherInstall.Value), new("joi", "studio-mac.local", Fingerprint: "old"), new("build", "studio-mac.local")];
        var data = PhoneData.New with { Computers = [new SavedComputer(PhoneRig.Studio) { KeysElsewhere = places }] };
        Assert.Equal(places, Assert.Single(PhoneStorage.ReadPhone(PhoneStorage.Write(data)).Computers).KeysElsewhere);
    }

    [Fact]
    public void A_file_from_before_the_mark_still_knows_a_key_that_worked()
    {
        var read = PhoneStorage.ReadPhone("{\"computers\":[{\"id\":\"studio\",\"name\":\"studio-mac\",\"host\":\"studio-mac.local\",\"user\":\"joi\",\"port\":22,\"hasKey\":true,\"lastConnected\":null}],\"lockOn\":true,\"lockAfterSeconds\":300}"u8);
        Assert.True(Assert.Single(read.Computers).KeyMayBeThere);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{\"computers\":null,\"lockOn\":false,\"lockAfterSeconds\":0}")]
    public void A_file_that_cannot_be_read_starts_with_the_lock_on(string text)
    {
        var read = PhoneStorage.ReadPhone(Encoding.UTF8.GetBytes(text));
        Assert.Empty(read.Computers);
        Assert.Equal((true, TimeSpan.FromMinutes(5)), (read.LockOn, read.LockAfter));
    }

    [Fact]
    public void A_computer_the_form_would_refuse_is_left_out()
    {
        var bytes = PhoneStorage.Write(PhoneData.New with { Computers = [new SavedComputer(PhoneRig.Studio with { Host = "-oProxyCommand=x" }), new SavedComputer(PhoneRig.Work)] });
        Assert.Equal(PhoneRig.Work, Assert.Single(PhoneStorage.ReadPhone(bytes).Computers).Computer);
    }

    [Fact]
    public void A_link_comes_back_with_its_pin_credential_and_install()
    {
        var link = new StoredLink(_pin, new DeviceCredential("made-up"), new PairedInstall(FakeComputer.FirstInstall, new DeviceId("phone-1")));
        Assert.Equal(link, PhoneStorage.ReadLink(PhoneStorage.Write(link)));
        Assert.Equal(new StoredLink(_pin), PhoneStorage.ReadLink(PhoneStorage.Write(new StoredLink(_pin))));
    }

    [Fact]
    public void A_damaged_link_trusts_nothing() => Assert.Equal(StoredLink.Empty, PhoneStorage.ReadLink("{\"pinType\":"u8));
}
