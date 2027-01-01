using Aw.Kernel;
using Aw.Sindri.Ui.Api.Workshop;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The workshop calls of the fake: settable answers (an unset one is SND-WORKSHOP-007), each call recorded.</summary>
internal sealed partial class FakeSindriApi
{
    private readonly List<string> _workshopCalls = [];

    /// <summary>What GetWorkshop answers.</summary>
    public Result<WorkshopView>? Workshop { get; set; }

    /// <summary>What ApproveWorkshop answers.</summary>
    public Result<WorkshopApprovalView>? WorkshopApproval { get; set; }

    /// <summary>What a start, a read of one run and a stop answer.</summary>
    public Result<WorkshopRunView>? WorkshopRun { get; set; }

    /// <summary>When set, StartWorkshop records its call and then waits for it (the start stays in flight).</summary>
    public TaskCompletionSource? StartWorkshopGate { get; set; }

    /// <summary>The runs.</summary>
    public IReadOnlyList<WorkshopRunView> WorkshopRuns { get; set; } = [];

    /// <summary>What GetWorkshopXray answers.</summary>
    public Result<WorkshopXrayView>? WorkshopXray { get; set; }

    /// <summary>What GetWorkshopBootstrap answers.</summary>
    public Result<WorkshopBootstrapView>? WorkshopBootstrap { get; set; }

    /// <summary>When set, GetWorkshopBootstrap records its call and then waits for it.</summary>
    public TaskCompletionSource? BootstrapWorkshopGate { get; set; }

    /// <summary>Every workshop call, as 'get', 'approve hash', 'start worktree', 'runs', 'run id' or 'stop id'.</summary>
    public IReadOnlyList<string> WorkshopCallLog { get { lock (_gate) { return [.. _workshopCalls]; } } }

    /// <summary>The worktree that GetWorkplace answers with.</summary>
    public CardWorkplaceView Workplace { get; set; } = new();

    /// <summary>Every GetWorkplace call, as 'card pr sessions'.</summary>
    public string? LastWorkplaceAsked { get; private set; }

    /// <inheritdoc />
    public Task<Result<CardWorkplaceView>> GetWorkplace(Uri api, string card, string? pr, IReadOnlyList<string> sessions, CancellationToken cancellationToken)
    {
        LastWorkplaceAsked = $"{card} {pr} {string.Join(',', sessions)}";
        return Task.FromResult(Results.Success(Workplace));
    }

    /// <inheritdoc />
    public Task<Result<WorkshopView>> GetWorkshop(Uri api, string? repo, string? worktree, CancellationToken cancellationToken) => Recorded("get", Workshop);

    /// <inheritdoc />
    public Task<Result<WorkshopApprovalView>> ApproveWorkshop(Uri api, ApproveWorkshopBody body, CancellationToken cancellationToken) => Recorded("approve " + body.Hash, WorkshopApproval);

    /// <inheritdoc />
    public async Task<Result<WorkshopRunView>> StartWorkshop(Uri api, StartWorkshopBody body, CancellationToken cancellationToken)
    {
        var answer = Recorded("start " + body.Worktree, WorkshopRun);
        if (StartWorkshopGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return await answer.ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<Result<WorkshopRunList>> ListWorkshopRuns(Uri api, CancellationToken cancellationToken) => Recorded<WorkshopRunList>("runs", new WorkshopRunList(WorkshopRuns));

    /// <inheritdoc />
    public Task<Result<WorkshopRunView>> GetWorkshopRun(Uri api, string run, CancellationToken cancellationToken) => Recorded("run " + run, WorkshopRun);

    /// <inheritdoc />
    public Task<Result<WorkshopRunView>> StopWorkshop(Uri api, string run, CancellationToken cancellationToken) => Recorded("stop " + run, WorkshopRun);

    /// <inheritdoc />
    public Task<Result<WorkshopXrayView>> GetWorkshopXray(Uri api, string run, CancellationToken cancellationToken) => Recorded("xray " + run, WorkshopXray);

    /// <inheritdoc />
    public async Task<Result<WorkshopBootstrapView>> GetWorkshopBootstrap(Uri api, string run, CancellationToken cancellationToken)
    {
        var answer = Recorded("bootstrap " + run, WorkshopBootstrap);
        if (BootstrapWorkshopGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return await answer.ConfigureAwait(false);
    }

    private Task<Result<T>> Recorded<T>(string call, Result<T>? answer)
    {
        lock (_gate)
        {
            _workshopCalls.Add(call);
        }

        return Task.FromResult(answer ?? new Error("SND-WORKSHOP-007", ErrorKind.NotFound, "no answer was set"));
    }
}
