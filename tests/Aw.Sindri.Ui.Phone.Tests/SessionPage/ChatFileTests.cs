using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Storage;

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
        new ChatFile(_folder, "studio-mac/claude-code/s1").Save(_chat);

        var read = new ChatFile(_folder, "studio-mac/claude-code/s1").Load();

        Assert.Equal((_chat.Draft, _chat.Conversation, _chat.Messages[0]), (read!.Draft, read.Conversation, Assert.Single(read.Messages)));
        Assert.Null(new ChatFile(_folder, "studio-mac/claude-code/s2").Load());
    }

    [Fact]
    public void Nothing_left_to_keep_leaves_no_file()
    {
        var file = new ChatFile(_folder, "s1");
        file.Save(_chat);

        file.Save(new KeptChat(string.Empty, TypedFor: null, "a", []));

        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public void A_broken_file_reads_as_nothing()
    {
        new ChatFile(_folder, "s1").Save(_chat);
        File.WriteAllText(Directory.GetFiles(_folder).Single(), "not json");

        Assert.Null(new ChatFile(_folder, "s1").Load());
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }
}
