using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.SessionPage;

/// <summary>What one chat keeps on the phone (issue 7040).</summary>
[Lane(TestLane.Integration)]
public sealed class ChatFileTests : IDisposable
{
    private static readonly KeptChat _chat = new("half", "a", "a", [new("id-1", "go on", DateTimeOffset.UnixEpoch, "May have arrived", CanRetry: true)]);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "aw-chat-" + RealTime.NewGuid().ToString("N"));

    [Fact]
    public void A_second_start_reads_what_the_first_saved_and_each_chat_has_its_own()
    {
        Open("claude-code/s1").Save(_chat);

        var read = Open("claude-code/s1").Load();

        Assert.Equal((_chat.Draft, _chat.Conversation, _chat.Messages[0]), (read!.Draft, read.Conversation, Assert.Single(read.Messages)));
        Assert.Null(Open("claude-code/s2").Load());
    }

    [Fact]
    public void Nothing_left_to_keep_leaves_no_file()
    {
        var file = Open("s1");
        file.Save(_chat);

        file.Save(new KeptChat(string.Empty, TypedFor: null, "a", []));

        Assert.Empty(Directory.GetFiles(_folder, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void A_broken_file_reads_as_nothing()
    {
        Open("s1").Save(_chat);
        File.WriteAllText(Directory.GetFiles(_folder, "*", SearchOption.AllDirectories).Single(), "not json");

        Assert.Null(Open("s1").Load());
    }

    [Fact]
    public void Removing_a_computer_takes_its_chats_and_no_other()
    {
        Open("s1").Save(_chat);
        new ChatFile(_folder, "laptop", "s1", TimeProvider.System).Save(_chat);

        ChatFile.Forget(_folder, "studio");

        Assert.Null(Open("s1").Load());
        Assert.NotNull(new ChatFile(_folder, "laptop", "s1", TimeProvider.System).Load());
    }

    [Fact]
    public void Removing_a_computer_from_the_phone_removes_its_chats()
    {
        var store = new InMemoryPhoneStore();
        var book = new PhoneBook(store);
        book.Put(PhoneRig.Studio);

        book.Remove(PhoneRig.Studio.Id);

        Assert.Equal([PhoneRig.Studio.Id.Value], store.Forgotten);
    }

    [Fact]
    public void A_file_that_nothing_wrote_for_thirty_days_goes()
    {
        Open("s1").Save(_chat);
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow().AddDays(31));

        Assert.Null(new ChatFile(_folder, "studio", "s1", clock).Load());
    }

    private ChatFile Open(string chat) => new(_folder, "studio", chat, TimeProvider.System);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }
}
