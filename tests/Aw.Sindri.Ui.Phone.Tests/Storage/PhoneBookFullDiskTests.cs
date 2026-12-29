using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Storage;

/// <summary>A full disk must not end the app: the book goes on with what it holds in memory.</summary>
[Lane(TestLane.Unit)]
public sealed class PhoneBookFullDiskTests
{
    [Fact]
    public void A_change_that_can_t_be_written_holds_in_memory_and_goes_out_with_the_next_write()
    {
        var store = new InMemoryPhoneStore();
        var book = new PhoneBook(store);
        store.Full = true;

        book.Put(PhoneRig.Studio);
        book.NoteConnected(PhoneRig.Studio.Id, KnownInstants.Epoch);
        book.NoteStartPrompt(PhoneRig.Studio.Id, "fix it");

        Assert.Equal("fix it", book.Find(PhoneRig.Studio.Id)?.StartPrompt);
        Assert.Empty(store.Data.Computers);

        store.Full = false;
        book.NoteStartPrompt(PhoneRig.Studio.Id, "fix it now");

        var saved = Assert.Single(store.Data.Computers);
        Assert.Equal(("fix it now", (DateTimeOffset?)KnownInstants.Epoch), (saved.StartPrompt, saved.LastConnected));
    }

    [Fact]
    public void A_change_that_changes_nothing_writes_a_book_that_is_not_on_the_disk()
    {
        var store = new InMemoryPhoneStore();
        var book = new PhoneBook(store);
        store.Full = true;
        book.Put(PhoneRig.Studio);
        store.Full = false;

        book.Put(PhoneRig.Studio);

        _ = Assert.Single(store.Data.Computers);
    }

    [Fact]
    public void What_must_be_on_the_disk_before_anything_goes_out_is_told_to_the_caller()
    {
        var store = new InMemoryPhoneStore();
        var book = new PhoneBook(store);
        book.Put(PhoneRig.Studio);
        store.Full = true;

        _ = Assert.Throws<IOException>(() => book.NoteKeyMayBeThere(PhoneRig.Studio.Id));
        _ = Assert.Throws<IOException>(() => book.NoteAddressGoes(PhoneRig.Studio.Id));
        _ = Assert.Throws<IOException>(() => book.SetLock(on: true, TimeSpan.FromMinutes(1)));

        var saved = book.Find(PhoneRig.Studio.Id);
        Assert.Equal((false, false), (saved?.KeyMayBeThere, saved?.MayHoldAddress));
    }

    [Fact]
    public void A_mark_that_already_holds_is_no_reason_to_stop_on_a_full_disk()
    {
        var store = new InMemoryPhoneStore();
        var book = new PhoneBook(store);
        book.Put(PhoneRig.Studio);
        book.NoteKeyMayBeThere(PhoneRig.Studio.Id);
        store.Full = true;
        book.NoteStartPrompt(PhoneRig.Studio.Id, "fix it");

        book.NoteKeyMayBeThere(PhoneRig.Studio.Id);

        Assert.True(book.Find(PhoneRig.Studio.Id)?.KeyMayBeThere);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_mark_holds_nothing_while_the_disk_still_lists_another_place(bool anotherWriteFails)
    {
        var store = new InMemoryPhoneStore();
        var book = new PhoneBook(store);
        book.Put(PhoneRig.Studio);
        book.NoteKeyMayBeThere(PhoneRig.Studio.Id);
        store.Full = true;
        book.Put(PhoneRig.Studio with { Host = "other.local" });
        if (anotherWriteFails)
        {
            book.NoteStartPrompt(PhoneRig.Studio.Id, "fix it");
        }

        _ = Assert.Throws<IOException>(() => book.NoteKeyMayBeThere(PhoneRig.Studio.Id));

        store.Full = false;
        book.NoteKeyMayBeThere(PhoneRig.Studio.Id);
        Assert.Equal("other.local", Assert.Single(store.Data.Computers).Computer.Host);
    }

    [Fact]
    public void A_start_that_can_t_be_written_is_told_to_the_caller_and_not_held()
    {
        var store = new InMemoryPhoneStore();
        var book = new PhoneBook(store);
        book.Put(PhoneRig.Studio);
        var sent = new SentStart(new("web", "codex", Prompt: null, Worktree: false, "actid0001"), KnownInstants.Epoch);
        store.Full = true;

        _ = Assert.Throws<IOException>(() => book.NoteStartSent(PhoneRig.Studio.Id, sent));

        Assert.Null(book.Find(PhoneRig.Studio.Id)?.StartSent);
        book.NoteStartSent(PhoneRig.Studio.Id, sent: null);
    }
}
