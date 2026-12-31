namespace Aw.Sindri.Contracts.Boards;

/// <summary>POST /sindri/attachments for the agent of a card.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Name">A file name, for its extension.</param>
/// <param name="Bytes">The file (base64 in JSON).</param>
public sealed record KeepCardPictureBody(string Card, string Name, ReadOnlyMemory<byte> Bytes);
