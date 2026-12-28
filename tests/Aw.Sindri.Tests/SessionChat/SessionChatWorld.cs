using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.SessionChat;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Mate;

namespace Aw.Sindri.Tests.SessionChat;

/// <summary>Agent sessions with a chat, in memory: what is observed, their transcripts, their terminals and the receipts.</summary>
internal sealed class SessionChatWorld
{
    public const string Session = "3970893f-0000-4000-8000-000000000001";
    public const string Other = "3970893f-0000-4000-8000-000000000002";
    public const string Tmux = "sindri-acme-shop";

    public SessionChatWorld()
    {
        Observe(InTmux());
        Transcript.Lines[Session] = [new(1, Yours: true, KnownInstants.Epoch, "what is left?"), new(2, Yours: false, KnownInstants.Epoch, "one test")];
    }

    public InMemorySessionSnapshot Snapshot { get; } = new();

    public FakeProcessTable Processes { get; } = new();

    public FakeMateTranscript Transcript { get; } = new();

    public FakeSessionTyping Typing { get; } = new();

    public InMemoryMateReceiptStore Receipts { get; } = new();

    public static SessionRef Ref(string session = Session, string provider = "claude-code") => new(AgentId.From(provider), SessionId.From(session));

    public static string Conversation(string session = Session, string provider = "claude-code", int pid = 1, long startTicks = 10) =>
        MateConversation.Of(provider, session, pid, startTicks);

    public static ObservedSession InTmux(string session = Session, string provider = "claude-code", SessionState state = SessionState.Idle,
        int pid = 1, long startTicks = 10, string tmux = Tmux, string socket = "sindri") =>
        new(Ref(session, provider), pid, startTicks, state, StateSource.Record, KnownInstants.Epoch)
        {
            IdKnown = true,
            Host = new HostInfo("tmux", "tmux") { Tmux = new TmuxFacts("/tmp/s", socket, tmux, "%1") },
        };

    public void Observe(params ObservedSession[] sessions) => Snapshot.Publish(new SessionSnapshot(sessions, [], [], KnownInstants.Epoch));

    public void End(ObservedSession session) => Snapshot.Publish(new SessionSnapshot([], [new EndedSession(session, KnownInstants.Epoch)], [], KnownInstants.Epoch));

    public ValueTask<Result<GetSessionMessagesResponse>> Read(long? after = null, string? conversation = null, long? before = null, SessionRef? session = null, CallerContext? caller = null) =>
        new GetSessionMessagesService(Seats(), Transcript, Caller(caller)).Handle(new GetSessionMessagesRequest(session ?? Ref(), after, conversation, before), TestContext.Current.CancellationToken);

    public ValueTask<Result<MessageSessionResponse>> Send(int id, string text, string? conversation = null, SessionRef? session = null, CallerContext? caller = null) =>
        new MessageSessionService(Seats(), Typing, Receipts, Caller(caller)).Handle(
            new MessageSessionRequest(session ?? Ref(), Id(id), text, conversation ?? Conversation()), TestContext.Current.CancellationToken);

    public static string Id(int id) => string.Create(CultureInfo.InvariantCulture, $"0193f000-0000-7000-8000-{id:d12}");

    private SessionSeats Seats() => new(Snapshot, Typing, Processes);

    private static FixedCallerContextAccessor Caller(CallerContext? caller) => new(caller ?? A.Caller().Human().Build());
}
