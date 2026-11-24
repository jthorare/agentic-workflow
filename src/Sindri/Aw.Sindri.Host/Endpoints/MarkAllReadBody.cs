using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Features.MarkAllRead;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/messages/lists/unread/read and /unread (messages spec §8.2): '{conversations: [{id, ts}]}'.</summary>
/// <param name="Conversations">The pointers to set.</param>
internal sealed record MarkAllReadBody(IReadOnlyList<MarkAllReadBodyRow>? Conversations = null)
{
    /// <summary>The request.</summary>
    /// <param name="undo">True for the Undo route.</param>
    /// <returns>The request, or SND-CLI-003 for a missing list, id or ts.</returns>
    internal Result<MarkAllReadRequest> ToRequest(bool undo)
    {
        if (Conversations is null)
        {
            return SindriErrors.InvalidInput.With("'conversations' is required: a list of {id, ts}");
        }

        var pointers = new List<ReadPointer>(Conversations.Count);
        foreach (var row in Conversations)
        {
            if (string.IsNullOrEmpty(row.Id) || !MessageTs.TryParse(row.Ts, out var ts))
            {
                return SindriErrors.InvalidInput.With($"each pointer needs an 'id' and a Slack 'ts', not '{row.Id}' and '{row.Ts}'");
            }

            pointers.Add(new ReadPointer(row.Id, ts));
        }

        return new MarkAllReadRequest(pointers, undo);
    }
}
