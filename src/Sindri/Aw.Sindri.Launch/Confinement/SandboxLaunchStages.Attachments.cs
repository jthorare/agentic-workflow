using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Confinement;

internal sealed partial class SandboxLaunchStages
{
    /// <summary>The folder of the files a person gives this launch's agent, made on the host before the sandbox starts so a file kept later shows inside; null for none.</summary>
    public Func<LaunchRequest, CancellationToken, ValueTask<string?>> Attachments { get; init; } = static (_, _) => ValueTask.FromResult<string?>(null);
}
