using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.KeepAttachment;

/// <summary>The kept file.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Path">Its full path on the computer Sindri runs on: what an agent reads.</param>
public sealed record KeepAttachmentResponse(AttachmentId Id, string Path);
