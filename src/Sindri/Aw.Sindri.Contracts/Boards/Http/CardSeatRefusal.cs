namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Why nothing takes typed text.</summary>
/// <param name="Code">The code.</param>
/// <param name="Detail">What happened.</param>
/// <param name="Fix">What to do.</param>
public sealed record CardSeatRefusal(string Code, string Detail, string Fix)
{
    /// <summary>For a last failure, the session of the launch that failed; else null.</summary>
    public string? Session { get; init; }

    /// <inheritdoc />
    public override string ToString() => "CardSeatRefusal(hidden)";
}
