namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The command a 'command_gate' node runs.</summary>
/// <param name="Command">The program and its arguments; the first item is the program. No shell reads them.</param>
/// <param name="Cwd">The folder the command runs in.</param>
/// <param name="Timeout">How long it may run before it is killed.</param>
public sealed record CommandGateAsk(IReadOnlyList<string> Command, string Cwd, TimeSpan Timeout);
