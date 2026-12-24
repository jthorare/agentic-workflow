using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>
/// An in-memory <see cref="ICommandGatePort"/> for tests, held to <see cref="CommandGatePortContract"/>: it knows the programs 'true', 'false' and 'echo', refuses a folder that does not exist and a program it does not know,
/// and records every ask. It starts no process.
/// </summary>
public sealed class FakeCommandGatePort : ICommandGatePort
{
    private readonly List<CommandGateAsk> _asks = [];

    /// <summary>Every ask this fake received, in call order.</summary>
    public IReadOnlyList<CommandGateAsk> Asks => _asks;

    /// <inheritdoc />
    public ValueTask<Result<CommandGateRun>> Run(CommandGateAsk ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        cancellationToken.ThrowIfCancellationRequested();
        _asks.Add(ask);
        Result<CommandGateRun> answer = !Directory.Exists(ask.Cwd)
            ? SindriErrors.GraphBlockFailed.With($"the folder '{ask.Cwd}' does not exist, so nothing ran")
            : ask.Command[0] switch
            {
                "true" => new CommandGateRun(0, string.Empty, string.Empty),
                "false" => new CommandGateRun(1, string.Empty, string.Empty),
                "echo" => new CommandGateRun(0, string.Join(' ', ask.Command.Skip(1)) + "\n", string.Empty),
                _ => SindriErrors.GraphBlockFailed.With($"the program '{ask.Command[0]}' was not found, so nothing ran"),
            };
        return ValueTask.FromResult(answer);
    }
}
