using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Storage;

/// <summary>The start form's prompt is in memory at every key, and in the file half a second later.</summary>
[Lane(TestLane.Unit)]
public sealed class PhoneBookLateWriteTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly InMemoryPhoneStore _store = new();
    private readonly PhoneBook _book;

    public PhoneBookLateWriteTests()
    {
        _book = new PhoneBook(_store, new LateWrites(_clock));
        _book.Put(PhoneRig.Studio);
        _store.Writes.Clear();
    }

    [Fact]
    public void Keys_write_the_file_once_and_memory_at_once()
    {
        _book.NoteStartPrompt(PhoneRig.Studio.Id, "f");
        _book.NoteStartPrompt(PhoneRig.Studio.Id, "fix");

        Assert.Equal("fix", _book.Find(PhoneRig.Studio.Id)?.StartPrompt);
        Assert.Empty(_store.Writes);
        _clock.Advance(TimeSpan.FromMilliseconds(500));

        _ = Assert.Single(_store.Writes);
        Assert.Equal("fix", _store.Data.Computers[0].StartPrompt);
    }

    [Fact]
    public void A_cleared_prompt_and_a_sent_start_are_written_at_once()
    {
        _book.NoteStartPrompt(PhoneRig.Studio.Id, "fix");
        var sent = new SentStart(new("web", "codex", "fix", Worktree: false, "actid0001"), KnownInstants.Epoch);

        _book.NoteStartSent(PhoneRig.Studio.Id, sent);
        Assert.Equal(("fix", sent), (_store.Data.Computers[0].StartPrompt, _store.Data.Computers[0].StartSent));

        _book.NoteStartPrompt(PhoneRig.Studio.Id, string.Empty);
        Assert.Null(_store.Data.Computers[0].StartPrompt);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_waiting_write_that_fails_is_tried_again_by_the_next_change_or_a_flush(bool flush)
    {
        _store.Full = true;
        _book.NoteStartPrompt(PhoneRig.Studio.Id, "fix");
        _clock.Advance(TimeSpan.FromMilliseconds(500));
        _store.Full = false;

        if (flush)
        {
            _book.Flush();
        }
        else
        {
            _book.NoteStartPrompt(PhoneRig.Studio.Id, "fix");
            _clock.Advance(TimeSpan.FromMilliseconds(500));
        }

        Assert.Equal("fix", _store.Data.Computers[0].StartPrompt);
    }

    [Fact]
    public void A_key_does_not_wait_for_the_timer_s_write()
    {
        var returned = false;
        _book.NoteStartPrompt(PhoneRig.Studio.Id, "fix");
        _store.Writing = () =>
        {
            _store.Writing = null;
            var key = new Thread(() => _book.NoteStartPrompt(PhoneRig.Studio.Id, "fix it"));
            key.Start();
            returned = key.Join(TimeSpan.FromSeconds(5));
        };

        _clock.Advance(TimeSpan.FromMilliseconds(500));

        Assert.True(returned);
        _clock.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal("fix it", _store.Data.Computers[0].StartPrompt);
    }

    [Fact]
    public void A_removed_computer_s_waiting_write_is_made_before_its_chats_go()
    {
        _book.NoteStartPrompt(PhoneRig.Studio.Id, "fix");
        var before = -1;
        _store.Forgetting = () => before = _store.Writes.Count;

        _book.Remove(PhoneRig.Studio.Id);
        _clock.Advance(TimeSpan.FromMilliseconds(500));

        Assert.Equal((2, 2), (before, _store.Writes.Count));
    }
}
