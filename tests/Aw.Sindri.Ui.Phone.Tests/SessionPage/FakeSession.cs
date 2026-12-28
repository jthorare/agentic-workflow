using Avalonia.Controls;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Terminal;

namespace Aw.Sindri.Ui.Phone.Tests.SessionPage;

/// <summary>A session on a made-up computer, its terminals and what the phone keeps of it.</summary>
internal sealed class FakeSession : ISessionSource, IChatMemory
{
    internal static readonly DateTimeOffset At = new(2026, 1, 1, 9, 14, 0, TimeSpan.Zero);

    internal Result<SessionRead> Now { get; set; } = View("idle", Said(1, "mate", "Ready."));

    internal List<MateMessageBody> Sent { get; } = [];

    internal Func<MateMessageBody, Result<MateMessageResult>> Answer { get; set; } = static b => new MateMessageResult(b.Id, "delivered");

    /// <summary>Gets or sets the answer of a send that stays open until the test gives it.</summary>
    internal TaskCompletionSource<Result<MateMessageResult>>? Held { get; set; }

    /// <summary>Gets or sets a read that is still on its way.</summary>
    internal TaskCompletionSource<Result<SessionRead>>? Waiting { get; set; }

    internal int Reads { get; private set; }

    internal int Streams { get; private set; }

    internal KeptChat? Kept { get; private set; }

    public KeptChat? Load() => Kept;

    /// <summary>Gets every save, the oldest first.</summary>
    internal List<KeptChat> Saves { get; } = [];

    public void Save(KeptChat chat)
    {
        Kept = chat;
        Saves.Add(chat);
    }

    public Task<Result<SessionRead>> Read(long? after, string? conversation, CancellationToken cancellationToken)
    {
        Reads++;
        return Waiting?.Task ?? Task.FromResult(Now);
    }

    /// <summary>Gets or sets what a read of older messages answers.</summary>
    internal Result<MateMessagesView> Older { get; set; } = SindriUiErrors.Unreachable.With("not here");

    public Task<Result<MateMessagesView>> ReadOlder(long before, string conversation, CancellationToken cancellationToken) => Task.FromResult(Older);

    public Task<Result<MateMessageResult>> Send(MateMessageBody body, CancellationToken cancellationToken)
    {
        Sent.Add(body);
        return Held?.Task ?? Task.FromResult(Answer(body));
    }

    internal static Result<SessionRead> View(string state, params MateMessageView[] messages) => new SessionRead(new MateMessagesView("a", state, messages));

    internal static Result<SessionRead> NoChat() => new SessionRead(new MateMessagesView(Conversation: null, "unknown", []));

    internal static MateMessageView Said(long seq, string from, string text) => new(seq, from, At, text);

    internal IWallTerminal Open()
    {
        Streams++;
        return new Screen(() => Streams--);
    }

    private sealed class Screen(Action closed) : IWallTerminal
    {
        public Control View { get; } = new Border { Child = new TextBox() };

        public void Dispose() => closed();
    }
}
