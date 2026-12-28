using Aw.Architecture.Tests.Fixtures.CycleAsyncLambda.Core.Right;

namespace Aw.Architecture.Tests.Fixtures.CycleAsyncLambda.Core.Left;

internal sealed class LeftNode
{
    public static void Pong()
    {
    }

    public static Func<Task> Later() => static async () =>
    {
        await Task.Yield();
        RightNode.Ping();
    };
}
