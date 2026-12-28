using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Instructions;

namespace Aw.Sindri.Testing;

/// <summary>The in-memory <see cref="IStandingInstructions"/>. Passes <see cref="StandingInstructionsContract"/>.</summary>
public sealed class FakeStandingInstructions : IStandingInstructions
{
    private readonly Dictionary<string, string> _texts = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <inheritdoc/>
    public ValueTask<Result<StandingTexts>> Read(BoardId? board, CancellationToken cancellationToken)
    {
        var all = _texts.GetValueOrDefault(string.Empty, string.Empty);
        var own = board is { } id ? _texts.GetValueOrDefault(id.Value, string.Empty) : string.Empty;
        return ValueTask.FromResult(Results.Success(new StandingTexts(all, own)));
    }

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Write(BoardId? board, string text, string? baseVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        var key = board is { } id ? id.Value : string.Empty;
        lock (_gate)
        {
            var current = _texts.GetValueOrDefault(key, string.Empty);
            if (baseVersion is not null && !string.Equals(StandingTexts.VersionOf(current), baseVersion, StringComparison.Ordinal))
            {
                return ValueTask.FromResult<Result<Unit>>(StandingTexts.Stale(current));
            }

            _texts[key] = text;
            return ValueTask.FromResult(Results.Success(default(Unit)));
        }
    }
}
