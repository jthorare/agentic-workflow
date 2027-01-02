using System.Text;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Storage;

[Trait("Lane", "unit")]
public sealed class PhoneStorageTests
{
    private static readonly HostKeyPin _pin = new("ssh-ed25519", "nThbg6kXUpJWGl7E1IGOCspRomTxdCARLviKw6E5SY8");

    [Fact]
    public void A_file_from_before_notifications_reads_with_every_switch_off()
    {
        var (data, whole) = PhoneStorage.ReadPhone("{\"computers\":[{\"id\":\"studio\",\"name\":\"studio-mac\",\"host\":\"studio-mac.local\",\"user\":\"joi\",\"port\":22,\"hasKey\":true,\"lastConnected\":null,\"keyMayBeThere\":true,\"passwordWentOut\":false,\"keysElsewhere\":[],\"pinnedHost\":null}],\"lockOn\":true,\"lockAfterSeconds\":300,\"setAside\":null,\"version\":1}"u8);

        Assert.True(whole);
        Assert.Equal(NoticeKinds.All, data!.Notices);
        var saved = Assert.Single(data.Computers);
        Assert.Equal((false, false, false, false), (saved.WantsNotices, saved.MayHoldAddress, saved.AddressConfirmed, saved.LacksAppleKey));
    }

    [Fact]
    public void The_chosen_alerts_and_the_Mates_replies_are_kept()
    {
        var data = PhoneData.New with { Notices = new NoticeKinds(NeedsYou: false, PrReady: true, MateUpdate: false), MateReplies = true };

        var (read, _) = PhoneStorage.ReadPhone(PhoneStorage.Write(data));

        Assert.Equal((data.Notices, true), (read!.Notices, read.MateReplies));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Another_machine_or_install_under_the_same_entry_holds_no_address(bool machine)
    {
        var store = new InMemoryPhoneStore { Data = PhoneData.New with { Computers = [new SavedComputer(PhoneRig.Studio) { WantsNotices = true, MayHoldAddress = true, AddressConfirmed = true, LacksAppleKey = true }] } };
        var book = new PhoneBook(store);

        if (machine)
        {
            book.NoteNewMachine(PhoneRig.Studio.Id, fingerprint: null);
        }
        else
        {
            book.NoteNewInstall(PhoneRig.Studio.Id, new InstallChange(Was: null, Now: null));
        }

        var saved = store.Data.Computers[0];
        Assert.Equal((true, false, false, false), (saved.WantsNotices, saved.MayHoldAddress, saved.AddressConfirmed, saved.LacksAppleKey));
    }

    [Fact]
    public void Each_computers_switch_and_what_it_holds_are_kept()
    {
        var data = PhoneData.New with { Computers = [new SavedComputer(PhoneRig.Studio) { WantsNotices = true, MayHoldAddress = true, AddressConfirmed = true, LacksAppleKey = true }] };

        var read = PhoneStorage.ReadPhone(PhoneStorage.Write(data)).Data!;

        Assert.Equal(data.Computers, read.Computers);
    }

    [Fact]
    public void The_boards_opened_last_and_the_starred_ones_are_kept_for_each_computer()
    {
        var store = new InMemoryPhoneStore { Data = PhoneData.New with { Computers = [new SavedComputer(PhoneRig.Studio), new SavedComputer(PhoneRig.Work)] } };
        var picks = BoardPicks.None.Opened("brd_1").Opened("brd_2").Opened("brd_1").Starred("brd_9");

        new PhoneBook(store).NoteBoards(PhoneRig.Studio.Id, picks);

        var read = PhoneStorage.ReadPhone(PhoneStorage.Write(store.Data)).Data!;
        Assert.Equal(["brd_1", "brd_2"], read.Computers[0].Boards.Recent, StringComparer.Ordinal);
        Assert.Equal(["brd_9"], read.Computers[0].Boards.Favorites, StringComparer.Ordinal);
        Assert.Same(BoardPicks.None, read.Computers[1].Boards);
    }

    [Fact]
    public void The_computers_and_the_lock_come_back_as_they_were()
    {
        var data = new PhoneData(
            [new SavedComputer(PhoneRig.Studio, HasKey: true, KnownInstants.Epoch), new SavedComputer(PhoneRig.Work with { Port = 2222 })], LockOn: false, TimeSpan.FromMinutes(1));
        var read = PhoneStorage.ReadPhone(PhoneStorage.Write(data)).Data!;
        Assert.Equal(data.Computers, read.Computers);
        Assert.Equal((data.LockOn, data.LockAfter), (read.LockOn, read.LockAfter));
    }

    [Fact]
    public void What_may_be_on_a_computer_comes_back_too()
    {
        var data = PhoneData.New with { Computers = [new SavedComputer(PhoneRig.Studio) { KeyMayBeThere = true, PasswordWentOut = true, PinnedHost = "studio-old.local" }, new SavedComputer(PhoneRig.Work)] };
        Assert.Equal(data.Computers, PhoneStorage.ReadPhone(PhoneStorage.Write(data)).Data!.Computers);
    }

    [Fact]
    public void The_other_places_with_the_key_come_back_too()
    {
        KeyLeft[] places = [new("joi", "studio-mac.local", FakeComputer.OtherInstall.Value), new("joi", "studio-mac.local", Fingerprint: "old"), new("build", "studio-mac.local")];
        var data = PhoneData.New with { Computers = [new SavedComputer(PhoneRig.Studio) { KeysElsewhere = places }] };
        Assert.Equal(places, Assert.Single(PhoneStorage.ReadPhone(PhoneStorage.Write(data)).Data!.Computers).KeysElsewhere);
    }

    [Fact]
    public void A_file_from_before_the_mark_still_knows_a_key_that_worked()
    {
        var read = PhoneStorage.ReadPhone("{\"computers\":[{\"id\":\"studio\",\"name\":\"studio-mac\",\"host\":\"studio-mac.local\",\"user\":\"joi\",\"port\":22,\"hasKey\":true,\"lastConnected\":null}],\"lockOn\":true,\"lockAfterSeconds\":300}"u8).Data!;
        Assert.True(Assert.Single(read.Computers).KeyMayBeThere);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{\"computers\":null,\"lockOn\":false,\"lockAfterSeconds\":0}")]
    public void A_file_that_cannot_be_read_gives_no_data(string text) => Assert.Null(PhoneStorage.ReadPhone(Encoding.UTF8.GetBytes(text)).Data);

    [Fact]
    public void A_computer_the_form_would_refuse_is_left_out()
    {
        var bytes = PhoneStorage.Write(PhoneData.New with { Computers = [new SavedComputer(PhoneRig.Studio with { Host = "-oProxyCommand=x" }), new SavedComputer(PhoneRig.Work)] });
        Assert.Equal(PhoneRig.Work, Assert.Single(PhoneStorage.ReadPhone(bytes).Data!.Computers).Computer);
    }

    [Fact]
    public void A_link_comes_back_with_its_pin_credential_and_install()
    {
        var link = new StoredLink(_pin, new DeviceCredential("made-up"), new PairedInstall(FakeComputer.FirstInstall, new DeviceId("phone-1")));
        Assert.Equal(link, PhoneStorage.ReadLink(PhoneStorage.Write(link)));
        Assert.Equal(new StoredLink(_pin), PhoneStorage.ReadLink(PhoneStorage.Write(new StoredLink(_pin))));
    }

    [Fact]
    public void No_entry_bytes_that_were_written_reads_as_a_new_computer() => Assert.Equal(StoredLink.Empty, PhoneStorage.ReadLink(PhoneStorage.Write(StoredLink.Empty)));

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("not json")]
    [InlineData("{\"pinType\":")]
    [InlineData("{\"version\":2,\"pinType\":\"ssh-ed25519\",\"pinSha256\":\"made-up\"}")]
    [InlineData("{\"pinType\":\"ssh-ed25519\"}")]
    [InlineData("{\"credential\":\"made-up\",\"device\":\"phone-1\"}")]
    public void A_damaged_link_is_never_a_new_computer(string text) => Assert.Equal(StoredLink.Unreadable, PhoneStorage.ReadLink(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void No_file_yet_is_a_first_start_and_writes_nothing()
    {
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, "computers.json");

        Assert.Equal(PhoneData.New, PhoneStorage.Load(path, new FakeTimeProvider(KnownInstants.Epoch)));
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("{\"computers\":[{\"id\":\"studio\",\"na")]
    [InlineData("{\"version\":2,\"computers\":[],\"lockOn\":false,\"lockAfterSeconds\":0}")]
    public void A_file_that_cannot_be_read_is_kept_aside_and_stays_said_after_a_restart(string text)
    {
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, "computers.json");
        File.WriteAllText(path, text);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);

        var first = PhoneStorage.Load(path, clock);
        var second = PhoneStorage.Load(path, clock);

        Assert.NotNull(first.SetAside);
        Assert.Equal(first.SetAside, second.SetAside);
        Assert.Equal(text, File.ReadAllText(Path.Combine(folder.Path, first.SetAside)));
        Assert.True(first.LockOn);
        File.WriteAllBytes(path, PhoneStorage.Write(first with { Computers = [new SavedComputer(PhoneRig.Work)] }));
        Assert.Equal(text, File.ReadAllText(Path.Combine(folder.Path, first.SetAside)));
    }

    [Fact]
    public void A_computer_that_is_left_out_leaves_the_whole_file_aside_as_well()
    {
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, "computers.json");
        var bytes = PhoneStorage.Write(PhoneData.New with { Computers = [new SavedComputer(PhoneRig.Studio with { Host = "-oProxyCommand=x" }) { KeyMayBeThere = true }, new SavedComputer(PhoneRig.Work)] });
        File.WriteAllBytes(path, bytes);

        var read = PhoneStorage.Load(path, new FakeTimeProvider(KnownInstants.Epoch));

        Assert.Equal(PhoneRig.Work, Assert.Single(read.Computers).Computer);
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(folder.Path, read.SetAside!)));
    }
}
