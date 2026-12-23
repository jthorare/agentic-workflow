using Aw.Architecture.Tests.Fixtures.CycleAsyncLambda.Core.Left;

namespace Aw.Architecture.Tests.Fixtures.CycleAsyncLambda.Core.Right;

internal sealed class RightNode
{
    public static void Ping()
    {
    }

    public static void Back() => LeftNode.Pong();
}
