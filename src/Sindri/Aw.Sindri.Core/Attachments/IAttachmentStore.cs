using Aw.Kernel;

namespace Aw.Sindri.Core.Attachments;

/// <summary>
/// The files a person gave an agent (issue 6083): one folder per owner under Sindri's home, files 0600 and folders 0700. An owner is a card, a launch that
/// works for no card, or <see cref="AttachmentFolder.NoCard"/>.
/// </summary>
public interface IAttachmentStore
{
    /// <summary>The folder of an owner, made when it isn't there yet.</summary>
    /// <param name="owner">The owner, as <see cref="AttachmentFolder.OfLaunch"/> names it.</param>
    /// <returns>Its full path, or why it couldn't be made.</returns>
    public Result<string> Folder(string owner);

    /// <summary>Keeps a file under a name Sindri makes: the original name gives the extension only, when the bytes don't.</summary>
    /// <param name="owner">The owner, as <see cref="AttachmentFolder.OfLaunch"/> names it.</param>
    /// <param name="bytes">The file.</param>
    /// <param name="name">The name it had where it came from, or null.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The kept file.</returns>
    public ValueTask<Result<KeptAttachment>> Keep(string owner, ReadOnlyMemory<byte> bytes, string? name, CancellationToken cancellationToken);
}
