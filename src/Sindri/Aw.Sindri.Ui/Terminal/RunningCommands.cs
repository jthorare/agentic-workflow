namespace Aw.Sindri.Ui.Terminal;

/// <summary>What a stop of an agent would end with it.</summary>
/// <param name="Commands">The first commands, one line each.</param>
/// <param name="More">How many more run.</param>
internal sealed record RunningCommands(IReadOnlyList<string> Commands, int More);
