using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sandbox.Denials;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>The per-launch files a node's runtime reads and marks: the launcher's marker files and the sandbox's denial counters.</summary>
/// <param name="Launches">The per-launch marker files.</param>
/// <param name="Denials">The denial counters.</param>
internal sealed record AgentNodeFiles(ILaunchFiles Launches, IDenialFiles Denials);
