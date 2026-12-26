using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.KeepAttachment;

/// <summary>The kept file.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Held">True when the agent is asking something, or its screen can't be read: the path must not be typed now.</param>
/// <param name="Path">Its full path on the computer Sindri runs on: what an agent reads.</param>
public sealed record KeepAttachmentResponse(AttachmentId Id, string Path, bool Held = false);
