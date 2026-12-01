using Aw.Kernel;

namespace Aw.Sindri.Host.Commands;

/// <summary>'sindri wf test': a red stub until the fix builds it.</summary>
internal static class WfTestCommand
{
    internal static Task<int> Run(string[] args, RecipeDesk desk, Output output, CancellationToken ct, TimeSpan? poll = null)
    {
        _ = (args, desk, output, ct, poll);
        throw new NotSupportedException("wf test is not built yet");
    }
}
