using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Infrastructure.Processes;

/// <summary>
/// The live 'command_gate' port: one process through <see cref="IToolRunner"/> (an argument list, no shell), in the node's folder. It keeps the last 40,000 characters of standard output (held that way while it is read) and 8,000 of standard error
/// so a node's stored output stays under its 64 KB cap and the end of a long log (a plan's summary line) survives.
/// </summary>
/// <param name="runner">Runs the process.</param>
internal sealed class ProcessCommandGateRunner(IToolRunner runner) : ICommandGatePort
{
    private const int KeepStdout = 40_000;

    private const int KeepStderr = 8_000;

    public async ValueTask<Result<CommandGateRun>> Run(CommandGateAsk ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        if (!Directory.Exists(ask.Cwd))
        {
            return Failed($"the folder '{ask.Cwd}' does not exist, so nothing ran");
        }

        // why: the runner blocks until the process ends, and a command may run for many minutes, so the call leaves the caller's thread
        var run = await Task.Run(() => runner.Run(ask.Command[0], [.. ask.Command.Skip(1)], ask.Timeout, new ToolRunOptions(WorkingDirectory: ask.Cwd, StandardOutputTail: KeepStdout), cancellationToken), cancellationToken).ConfigureAwait(false);
        return run.Outcome switch
        {
            ToolOutcome.Missing => Failed($"the program '{ask.Command[0]}' was not found, so nothing ran"),
            ToolOutcome.Cancelled => Failed("the run was cancelled and the command was stopped"),
            ToolOutcome.TimedOut => new CommandGateRun(-1, string.Empty, string.Empty, TimedOut: true),
            ToolOutcome.Exited => new CommandGateRun(run.ExitCode, run.Output, Tail(run.Error)),
            _ => Failed("the command ended in a way this build does not know, so its result can't be trusted"),
        };
    }

    private static string Tail(string text) => text.Length <= KeepStderr ? text : "(cut) " + text[^KeepStderr..];

    private static Error Failed(string message) => SindriErrors.GraphBlockFailed.With(message);
}
