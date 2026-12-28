using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>iOS can end the app in the middle of a send: the text and its id are there at the next start, so nothing is lost or sent twice.</summary>
[Trait("Lane", "unit")]
public sealed class CardReplyKeptTests : IDisposable
{
    private const string Ready = """{"availability":"ready","route":"terminal","target":"t1"}""";

    private readonly CannedSindri _sindri = new();
    private readonly TempFolder _folder = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly HttpClient _http;

    public CardReplyKeptTests()
    {
        _http = new HttpClient(_sindri);
        Says(Ready);
    }

    public void Dispose()
    {
        _http.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task A_typed_text_is_there_after_a_restart_and_an_emptied_box_leaves_no_file()
    {
        await Type(Start(), "Ship it");

        var again = Start();

        Assert.Equal("Ship it", again.Draft);
        again.Draft = string.Empty;
        Assert.Empty(Files());
    }

    [Fact]
    public async Task The_reply_and_its_id_are_on_disk_before_it_is_sent_and_gone_once_it_arrived()
    {
        var talk = Start();
        await Type(talk, "Ship it");
        _sindri.On(SeatJson.Reply, """{"replyId":"x","outcome":"delivered"}""");
        var held = _sindri.Hold(SeatJson.Reply);

        var sending = talk.Send.Run();
        var onDisk = await File.ReadAllTextAsync(Assert.Single(Files()), TestContext.Current.CancellationToken);
        held.SetResult();
        await sending;

        Assert.Contains(IdOf(0), onDisk, StringComparison.Ordinal);
        Assert.Empty(Files());
    }

    [Fact]
    public async Task A_reply_cut_off_by_a_restart_goes_again_under_the_same_id()
    {
        var first = Start();
        await Type(first, "Ship it");
        await first.Send.Run();
        var again = Start();
        Assert.Equal(("Ship it", CardLabels.NoAnswer, true), (again.Draft, again.Note, again.ShowsBox));
        _sindri.On(SeatJson.Reply, """{"replyId":"x","outcome":"delivered"}""");

        await again.Read();
        await again.Send.Run();

        Assert.Equal((2, _sindri.Sent[0]), (_sindri.Sent.Count, _sindri.Sent[1]));
        Assert.Empty(Files());
    }

    [Fact]
    public async Task A_reply_that_the_history_names_after_a_restart_is_not_sent_again()
    {
        var first = Start();
        await Type(first, "Ship it");
        await first.Send.Run();
        var again = Start();
        Says(Ready, $$"""{"replyId":"{{IdOf(0)}}","caller":"human:app","text":"Ship it","at":"{{KnownInstants.Epoch:O}}"}""");

        await again.Read();

        Assert.Equal((string.Empty, CardLabels.Delivered), (again.Draft, again.Note));
        _ = Assert.Single(_sindri.Sent);
        Assert.Empty(Files());
    }

    [Fact]
    public async Task A_text_typed_for_one_agent_asks_before_it_goes_to_another_after_a_restart()
    {
        await Type(Start(), "Ship it");
        Says("""{"availability":"ready","route":"terminal","target":"t2"}""");
        var again = Start();
        await again.Read();

        await again.Send.Run();

        Assert.Equal(CardLabels.TapAgain, again.Note);
        Assert.Empty(_sindri.Sent);
    }

    [Fact]
    public async Task A_wake_cut_off_by_a_restart_is_the_same_request_again()
    {
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat()));
        var first = Start();
        await Type(first, "Ship it");
        await first.Send.Run();
        var again = Start();
        await again.Read();

        await again.Send.Run();

        Assert.Equal((2, _sindri.Sent[0]), (_sindri.Sent.Count, _sindri.Sent[1]));
    }

    [Fact]
    public async Task Old_files_go_with_one_sweep_and_not_with_every_card_and_cards_are_forgotten_without_the_chats()
    {
        await Type(Start(), "Ship it");
        var old = Assert.Single(Files());
        File.SetLastWriteTimeUtc(old, KnownInstants.Epoch.UtcDateTime.AddDays(-31));

        _ = ChatFile.Card(_folder.Path, "studio", "card_2", _clock);
        Assert.True(File.Exists(old));
        ChatFile.Sweep(_folder.Path, _clock);
        Assert.False(File.Exists(old));

        await Type(Start(), "Ship it");
        new ChatFile(_folder.Path, "studio", "claude-code/s1", _clock).Save(new KeptChat("half", TypedFor: null, "a", []));
        ChatFile.ForgetCards(_folder.Path, "studio");

        Assert.Equal("half", new ChatFile(_folder.Path, "studio", "claude-code/s1", _clock).Load()!.Draft);
        _ = Assert.Single(Files());
    }

    private CardTalk Start()
    {
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = ComputerId.Create("studio").Value;
        secrets.Save(computer, new StoredLink(Credential: new DeviceCredential("made-up")), CancellationToken.None).AsTask().GetAwaiter().GetResult();
        return new CardTalk(
            RemoteSindri.Client(_http, secrets, computer, _clock),
            static () => RemoteSindri.Address(5000),
            "card_1",
            _clock,
            new CardChatMemory(ChatFile.Card(_folder.Path, "studio", "card_1", _clock)));
    }

    private static async Task Type(CardTalk talk, string text)
    {
        await talk.Read();
        talk.Draft = text;
    }

    private string[] Files() => Directory.GetFiles(_folder.Path, "*", SearchOption.AllDirectories);

    private void Says(string reply, params string[] replies) => _sindri.On(SeatJson.Detail, SeatJson.Card(reply, agent: null, string.Join(',', replies)));

    private string IdOf(int sent)
    {
        using var body = JsonDocument.Parse(_sindri.Sent[sent]);
        return body.RootElement.GetProperty("replyId").GetString()!;
    }
}
