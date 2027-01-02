using Aw.Kernel;
using Aw.Sindri.Ui.Api.Workshop;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The draft calls of the fake: settable answers, each call recorded with the other workshop calls.</summary>
internal sealed partial class FakeSindriApi
{
    /// <summary>What GetWorkshopDraft answers.</summary>
    public Result<WorkshopDraftView>? WorkshopDraft { get; set; }

    /// <summary>What WriteWorkshopDraft answers.</summary>
    public Result<WrittenWorkshopDraftView>? WrittenWorkshopDraft { get; set; }

    /// <summary>When set, GetWorkshopDraft records its call and then waits for it (the read stays in flight).</summary>
    public TaskCompletionSource? WorkshopDraftGate { get; set; }

    /// <summary>When set, WriteWorkshopDraft records its call and then waits for it (the write stays in flight).</summary>
    public TaskCompletionSource? WrittenWorkshopDraftGate { get; set; }

    /// <inheritdoc />
    public async Task<Result<WorkshopDraftView>> GetWorkshopDraft(Uri api, string worktree, CancellationToken cancellationToken)
    {
        var answer = Recorded("draft " + worktree, WorkshopDraft);
        if (WorkshopDraftGate is { } gate)
        {
            // no token: the answer arrives late, after the person left, and the view model must drop it
            await gate.Task.ConfigureAwait(false);
        }

        return await answer.ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result<WrittenWorkshopDraftView>> WriteWorkshopDraft(Uri api, WriteWorkshopDraftBody body, CancellationToken cancellationToken)
    {
        var answer = Recorded("write " + body.Hash, WrittenWorkshopDraft);
        if (WrittenWorkshopDraftGate is { } gate)
        {
            // no token: the answer arrives late, after the person left, and the view model must drop it
            await gate.Task.ConfigureAwait(false);
        }

        return await answer.ConfigureAwait(false);
    }
}
