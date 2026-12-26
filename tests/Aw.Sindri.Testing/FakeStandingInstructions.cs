using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Instructions;

namespace Aw.Sindri.Testing;

/// <summary>The in-memory <see cref="IStandingInstructions"/>. Passes <see cref="StandingInstructionsContract"/>.</summary>
public sealed class FakeStandingInstructions : IStandingInstructions
{
    private readonly Dictionary<string, string> _texts = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public ValueTask<Result<StandingTexts>> Read(BoardId? board, CancellationToken cancellationToken)
    {
        var all = _texts.GetValueOrDefault(string.Empty, string.Empty);
        var own = board is { } id ? _texts.GetValueOrDefault(id.Value, string.Empty) : string.Empty;
        return ValueTask.FromResult(Results.Success(new StandingTexts(all, own)));
    }

    /// <inheritdoc/>
    public ValueTask<Result<Unit>> Write(BoardId? board, string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        _texts[board is { } id ? id.Value : string.Empty] = text;
        return ValueTask.FromResult(Results.Success(default(Unit)));
    }
}
