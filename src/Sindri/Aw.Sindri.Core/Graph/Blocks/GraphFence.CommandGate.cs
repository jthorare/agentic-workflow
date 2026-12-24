using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

public static partial class GraphFence
{
    /// <summary>Wraps the command gate port: a test run starts no process, records "would have run" and answers exit code 0.</summary>
    /// <param name="live">The live port.</param>
    /// <returns>The fenced port.</returns>
    public static ICommandGatePort CommandGate(ICommandGatePort live) => new FencedCommandGate(live);

    private sealed class FencedCommandGate(ICommandGatePort live) : ICommandGatePort
    {
        public ValueTask<Result<CommandGateRun>> Run(CommandGateAsk ask, CancellationToken cancellationToken)
        {
            if (!GraphTestRecorder.Active)
            {
                return live.Run(ask, cancellationToken);
            }

            GraphTestRecorder.Record($"would have run: {string.Join(' ', ask.Command)} in {ask.Cwd}");
            return Done(new CommandGateRun(0, string.Empty, string.Empty));
        }
    }
}
