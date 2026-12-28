using Aw.Architecture.Tests.Fixtures.CycleAsyncMethod.Core.Left;

namespace Aw.Architecture.Tests.Fixtures.CycleAsyncMethod.Core.Right;

internal sealed class RightNode
{
    public static void Ping()
    {
    }

    public static void Back() => LeftNode.Pong();
}
