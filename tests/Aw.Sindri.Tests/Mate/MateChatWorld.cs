using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Mate;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Mate;

/// <summary>A Mate with a chat, in memory: its observed session, its transcript, its terminal and the receipts.</summary>
internal sealed class MateChatWorld
{
    public const string Session = "3970893f-0000-4000-8000-000000000001";

    public FakeTimeProvider Clock { get; } = new(KnownInstants.Epoch);

    public InMemorySessionSnapshot Snapshot { get; } = new();

    public FakeProcessTable Processes { get; } = new();

    public CountingRex Rex { get; } = new();

    public FakeMateTranscript Transcript { get; } = new();

    public FakeMateTerminal Terminal { get; } = new();

    public InMemoryMateReceiptStore Receipts { get; } = new();

    public MateChatWorld()
    {
        Observe(InTmux());
    }

    public static string Conversation(string session = Session, int pid = 1, long startTicks = 10) => MateConversation.Of("claude-code", session, pid, startTicks);

    public MateSeats Seats() => new(Snapshot, Terminal, Processes, Clock, Rex);

    public GetMateMessagesService Read(CallerContext? caller = null) => new(Seats(), Transcript, new FixedCallerContextAccessor(caller ?? A.Caller().Human().Build()));

    public MessageMateService Send(CallerContext? caller = null) => new(Seats(), Terminal, Receipts, new FixedCallerContextAccessor(caller ?? A.Caller().Human().Build()));

    public void Observe(params ObservedSession[] sessions) => Snapshot.Publish(new SessionSnapshot(sessions, [], [], KnownInstants.Epoch));

    public static ObservedSession InTmux(string session = Session, string provider = "claude-code", SessionState state = SessionState.Idle, long startTicks = 10, int pid = 1) =>
        Observed(session, provider, state, startTicks, pid) with { Host = new HostInfo("tmux", "tmux") { Tmux = new TmuxFacts("/tmp/s", "sindri", MateSession.Name, "%1") } };

    public static ObservedSession InRex(string block, string session = Session, int pid = 1, string provider = "claude-code", long startTicks = 10) =>
        Observed(session, provider, SessionState.Idle, startTicks, pid) with { Host = new HostInfo("terminal", "Rex") { RexBlock = block } };

    private static ObservedSession Observed(string session, string provider, SessionState state, long startTicks, int pid) =>
        new(new SessionRef(AgentId.From(provider), SessionId.From(session)), pid, startTicks, state, StateSource.Record, KnownInstants.Epoch) { IdKnown = true };

    /// <summary>A Rex that knows one Mate block, or none, and counts how often it is asked.</summary>
    internal sealed class CountingRex : IMateRexHost
    {
        public MateRexBlock? Block { get; set; }

        public int Asked { get; private set; }

        public ValueTask<MateRexBlock?> Find(CancellationToken cancellationToken)
        {
            Asked++;
            return ValueTask.FromResult(Block);
        }

        public ValueTask<bool?> Presence(CancellationToken cancellationToken) => ValueTask.FromResult<bool?>(Block is not null);

        public ValueTask<Kernel.Result<MateRexBlock?>> Start(string workDir, IReadOnlyList<string> argv, IReadOnlyDictionary<string, string> env, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask Stop(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
