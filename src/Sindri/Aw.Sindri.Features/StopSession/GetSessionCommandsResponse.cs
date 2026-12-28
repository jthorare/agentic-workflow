namespace Aw.Sindri.Features.StopSession;

/// <summary>What the agent still runs.</summary>
/// <param name="Commands">The first commands, each one line with secrets removed. Untrusted text.</param>
/// <param name="More">How many more run.</param>
internal sealed record GetSessionCommandsResponse(IReadOnlyList<string> Commands, int More);
