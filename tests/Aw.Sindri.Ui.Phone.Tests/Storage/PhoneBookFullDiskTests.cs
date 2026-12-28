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
