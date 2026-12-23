using Aw.Sindri.Core.Mate;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>Types into the Mate's terminal.</summary>
internal sealed class MateTerminal(TmuxSessionHost tmux, IToolRunner runner, Func<string, string?> environment, TimeProvider clock, IReadOnlyList<string>? systemFolders = null) : IMateTerminal
{
    public ValueTask<MateSend> Send(MateRexBlock? rex, string line, CancellationToken cancellationToken) => throw new NotSupportedException($"{tmux} {runner} {environment} {clock} {systemFolders}");
}
