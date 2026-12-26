using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.KeepAttachment;

/// <summary>Keeps a file a person gave an agent (issue 6083). Name a card, or the terminal's session, or neither (the home Mate).</summary>
/// <param name="Card">The card the file is for, or null.</param>
/// <param name="Session">The session whose terminal takes the path, '&lt;provider&gt;/&lt;id&gt;', or null.</param>
/// <param name="Name">The name the file had where it came from, or null; only its extension is used.</param>
/// <param name="Bytes">The file, at most 20 MB (base64 in JSON).</param>
public sealed record KeepAttachmentRequest(string? Card = null, string? Session = null, string? Name = null, ReadOnlyMemory<byte> Bytes = default) : ICommand<KeepAttachmentResponse>;
