using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

[Lane(TestLane.Unit)]
public sealed class CardCallerAgentTests
{
    private const string First = "LCH-00000000000000000000000000000001";
    private const string Resumed = "LCH-00000000000000000000000000000002";

    [Theory]
    [InlineData(Resumed, First, true)]    // the resumed agent answers for the line sent before
    [InlineData(First, First, false)]     // the launch it was resumed from no longer does
    [InlineData(Resumed, "LCH-00000000000000000000000000000003", false)]
    [InlineData("LCH-00000000000000000000000000000003", "LCH-00000000000000000000000000000003", true)]   // no row yet: itself only
    public async Task The_newest_launch_of_a_conversation_speaks_for_it(string caller, string sent, bool speaks)
    {
        var session = A.Caller().Human().Build() with { Class = CallerClass.Session, Actor = "session:cli", Launch = LaunchId.From(caller) };
        var views = new ConversationViews(ConversationViews.Ran(LaunchId.From(First), sequence: 1), ConversationViews.Ran(LaunchId.From(Resumed), sequence: 2));

        var read = await new CardCallerAgent(new FixedCallerContextAccessor(session), views).Read(TestContext.Current.CancellationToken);

        Assert.Equal(speaks, read.Value.SpeaksFor(sent));
    }
}
