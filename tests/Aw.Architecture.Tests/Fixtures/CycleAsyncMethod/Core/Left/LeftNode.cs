using Aw.Architecture.Tests.Fixtures.CycleAsyncMethod.Core.Right;

namespace Aw.Architecture.Tests.Fixtures.CycleAsyncMethod.Core.Left;

internal sealed class LeftNode
{
    public static void Pong()
    {
    }

    public static async Task Later()
    {
        await Task.Yield();
        RightNode.Ping();
    }
}
