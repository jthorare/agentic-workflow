using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Attachments;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Infrastructure.Attachments;

/// <summary><see cref="IAttachmentStore"/> on disk, one folder per owner under the home's attachments folder. The home is masked in a sandbox, so an agent there reads only the folder its plan binds.</summary>
internal sealed class FileAttachmentStore(string home) : IAttachmentStore
{
    private const string Folders = "attachments";

    public Result<string> Folder(string owner)
    {
        // why: the owner becomes a folder name; a card id may hold '.' and ':' but never a separator or '..', and nothing else is asked for here
        if (string.IsNullOrEmpty(owner) || string.Equals(owner, ".", StringComparison.Ordinal) || owner.Contains("..", StringComparison.Ordinal) || owner.AsSpan().ContainsAny('/', '\\', '\0'))
        {
            return SindriErrors.InvalidInput.With("That is no owner of attachments");
        }

        var root = Path.Combine(home, Folders);
        var folder = Path.Combine(root, owner);
        try
        {
            OwnerOnly.EnsureDirectory(root);
            OwnerOnly.EnsureDirectory(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.InvalidInput.With("The folder for the file couldn't be made: " + e.Message);
        }

        return folder;
    }

    public async ValueTask<Result<KeptAttachment>> Keep(string owner, ReadOnlyMemory<byte> bytes, string? name, CancellationToken cancellationToken)
    {
        var folder = Folder(owner);
        if (folder.IsError)
        {
            return folder.Error;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var id = AttachmentId.From("att_" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(folder.Value, id.Value + "." + AttachmentName.Extension(bytes.Span, name));
        try
        {
            await Task.Run(() => OwnerOnly.WriteAtomically(path, bytes.Span), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.InvalidInput.With("The file couldn't be written: " + e.Message);
        }

        return new KeptAttachment(id, path);
    }
}
