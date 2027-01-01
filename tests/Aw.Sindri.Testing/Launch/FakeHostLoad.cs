using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Testing.Launch;

/// <summary>A computer as busy as the test says; idle until then.</summary>
public sealed class FakeHostLoad : IHostLoad
{
    /// <summary>The load it answers.</summary>
    public HostLoad Load { get; set; } = new();

    /// <inheritdoc/>
    public ValueTask<HostLoad> Read(CancellationToken cancellationToken) => ValueTask.FromResult(Load);
}
