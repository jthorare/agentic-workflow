namespace Aw.Sindri.Contracts.Boards;

/// <summary>Why a seat takes no typed text.</summary>
public sealed record CardSeatRefusalView(string Code = "", string Detail = "", string Fix = "", string? Session = null)
{
    /// <inheritdoc />
    public override string ToString() => "CardSeatRefusalView(hidden)";
}
