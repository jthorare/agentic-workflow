using Aw.Kernel;
using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Api;

/// <summary>The todo note's setup calls (<see cref="SindriApiClient"/>, continued; todo spec §4.4).</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<TodoNoteCheckView>> CheckTodoNote(Uri api, string vault, string note, CancellationToken cancellationToken) =>
        Call<TodoNoteCheckView>(api, HttpMethod.Post, TodoRoutes.NoteCheck, cancellationToken, new CallOptions(Content: Payload.From(new TodoNoteTarget(vault,
            note), Json)));

    /// <inheritdoc />
    public Task<Result<TodoNoteImportedView>> ImportTodoNote(Uri api, string vault, string note, int expectOpen, CancellationToken cancellationToken) =>
        Call<TodoNoteImportedView>(api, HttpMethod.Post, TodoRoutes.NoteImport, cancellationToken,
            new CallOptions(Content: Payload.From(new TodoNoteImportBody(vault, note, expectOpen), Json)));

    /// <inheritdoc />
    public Task<Result<TodoNoteChangedView>> SetTodoNote(Uri api, string vault, string note, string? ifHash, CancellationToken cancellationToken) =>
        Call<TodoNoteChangedView>(api, HttpMethod.Post, TodoRoutes.NoteSet, cancellationToken, new CallOptions(Content: Payload.From(new TodoNoteSetBody(vault,
            note, ifHash), Json)));

    /// <inheritdoc />
    public Task<Result<TodoNoteChangedView>> StopTodoNote(Uri api, string? ifHash, CancellationToken cancellationToken) =>
        Call<TodoNoteChangedView>(api, HttpMethod.Post, TodoRoutes.NoteStop, cancellationToken,
            new CallOptions(Content: Payload.From(new TodoNoteStopBody(ifHash), Json)));
}
