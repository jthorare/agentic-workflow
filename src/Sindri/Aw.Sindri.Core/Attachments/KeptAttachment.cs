using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Attachments;

/// <summary>A kept file.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Path">Its full path on the computer Sindri runs on.</param>
public sealed record KeptAttachment(AttachmentId Id, string Path);
