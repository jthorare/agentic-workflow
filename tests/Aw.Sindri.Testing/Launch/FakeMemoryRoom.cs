using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Testing.Launch;

/// <summary>An <see cref="IMemoryRoom"/> whose answer the test sets.</summary>
public sealed class FakeMemoryRoom : IMemoryRoom
{
    /// <summary>What a start waits for, or null for room enough.</summary>
    public string? Low { get; set; }

    /// <inheritdoc/>
    public ValueTask<string?> Waits(CancellationToken cancellationToken) => ValueTask.FromResult(Low);
}
