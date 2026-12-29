namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>Why a seat takes no typed text.</summary>
internal sealed record CardSeatRefusalView(string Code = "", string Detail = "", string Fix = "", string? Session = null);
