using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Where a 'command_gate' node runs its command: one process, no shell, in a folder, once.</summary>
public interface ICommandGatePort
{
    /// <summary>Runs the command and waits for it to end.</summary>
    /// <param name="ask">The command and where and how long it runs.</param>
    /// <param name="cancellationToken">Cancels the run: the process is killed.</param>
    /// <returns>How the command ended, or why it could not start (a missing program or folder).</returns>
    public ValueTask<Result<CommandGateRun>> Run(CommandGateAsk ask, CancellationToken cancellationToken);
}
