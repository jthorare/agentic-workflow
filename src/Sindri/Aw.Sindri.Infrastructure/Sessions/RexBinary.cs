using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>The `rex` binary one operation runs: its full path and the run options that carry the safe PATH.</summary>
/// <param name="File">The full path of `rex`.</param>
/// <param name="Options">The environment change every call gets.</param>
internal sealed record RexBinary(string File, ToolRunOptions Options);
