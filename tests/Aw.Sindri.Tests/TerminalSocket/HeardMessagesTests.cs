using Aw.Kernel.Testing;
using Aw.Sindri.Features.TerminalSocket;

namespace Aw.Sindri.Tests.TerminalSocket;

/// <summary>The bound on what waits to be typed counts what was taken (issue 6692).</summary>
[Lane(TestLane.Unit)]
public sealed class HeardMessagesTests
{
    [Fact]
    public void A_refused_message_takes_no_room()
    {
        var heard = new HeardMessages();
        Assert.False(heard.TryAdd(new string('x', (4 * 1024 * 1024) + 1)));

        Assert.True(heard.TryAdd("x"));
    }
}
