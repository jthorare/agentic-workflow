using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.Mate;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Mate;

/// <summary>
/// Only the owner reads the conversation with the Mate and writes into it (issue 5668): at the computer, or on a paired device. The authorization table lets an agent
/// session run a command like this one, so both services refuse it themselves; any agent could else read what the owner said, or speak as the owner.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class MateChatCallerTests
{
    private const string Message = "0193f000-0000-7000-8000-000000000001";

    public static TheoryData<string> Refused => ["session", "launched", "mate", "service", "pairing", "none"];

    public static TheoryData<string> Allowed => ["human", "terminal", "device"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory, MemberData(nameof(Refused))]
    public async Task Nobody_else_reads_or_writes(string who)
    {
        var world = new MateChatWorld();
        world.Transcript.Lines[MateChatWorld.Session] = [new(1, Yours: true, KnownInstants.Epoch, "private")];
        var callers = new FixedCallerContextAccessor(Caller(who));

        var read = await new GetMateMessagesService(world.Seats(), world.Transcript, callers).Handle(new GetMateMessagesRequest(), Token);
        var sent = await new MessageMateService(world.Seats(), world.Terminal, world.Receipts, callers).Handle(new MessageMateRequest(Message, "hello", MateChatWorld.Conversation()), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, read.Error.Code);
        Assert.Equal(SindriErrors.AuthRefused.Code, sent.Error.Code);
        Assert.Empty(world.Transcript.Reads);
        Assert.Empty(world.Terminal.Typed);
        Assert.Empty(world.Receipts.Saved.Kept);
    }

    [Theory, MemberData(nameof(Allowed))]
    public async Task The_owner_reads_and_writes(string who)
    {
        var world = new MateChatWorld();
        world.Transcript.Lines[MateChatWorld.Session] = [new(1, Yours: true, KnownInstants.Epoch, "hello")];

        var read = await world.Read(Caller(who)).Handle(new GetMateMessagesRequest(), Token);
        var sent = await world.Send(Caller(who)).Handle(new MessageMateRequest(Message, "hello", MateChatWorld.Conversation()), Token);

        Assert.Equal("hello", Assert.Single(read.Value.Messages).Text);
        Assert.Equal("delivered", sent.Value.Outcome);
        Assert.Equal([(null, "hello")], world.Terminal.Typed);
    }

    private static CallerContext? Caller(string who) => who switch
    {
        "human" => A.Caller().Human().Client(ClientLabel.Ui).Build(),
        "terminal" => A.Caller().AtTerminal().Client(ClientLabel.Cli).Build(),
        "device" => CallerContext.Remote(DeviceId.From("dev_" + new string('0', 32)), new SequentialIdGenerator()),
        "session" => A.Caller().Session().Client(ClientLabel.Mcp).Build() with { HoldsHomeToken = true },
        "launched" => A.Caller().Launched().Build(),
        "mate" => A.Caller().Mate().Build(),
        "service" => A.Caller().Service("host").Build(),
        "pairing" => CallerContext.Remote(device: null, new SequentialIdGenerator()),
        _ => null,
    };
}
