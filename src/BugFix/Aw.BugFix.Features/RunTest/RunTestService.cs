using Aw.BugFix.Core.Model;
using Aw.BugFix.Core.Ports;
using Aw.BugFix.Core.Rules;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.BugFix.Features.RunTest;

internal sealed class RunTestService(IStateStore store, CheckExecution execution, IRunLedger ledger) : IService<RunTestRequest, RunTestResponse>
{
    public ValueTask<Result<RunTestResponse>> Handle(RunTestRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult(ledger.NotRecovered(request.StateDirectory).Bind(_ => store.Load(request.StateDirectory)).Bind(state => Run(request, state)));

    private Result<RunTestResponse> Run(RunTestRequest request, BugFixState state)
    {
        var run = execution.Execute(state, request.StateDirectory, request.WorkingDirectory, request.Check, request.Command);
        if (run.IsError)
        {
            return run.Error;
        }

        var (registered, record) = run.Value;

        // Registered under the lock, onto the current state: the run may have taken minutes.
        return store.Locked(request.StateDirectory, () => store.Load(request.StateDirectory).Map(fresh =>
        {
            store.Save(request.StateDirectory, fresh.Register(registered));
            return new RunTestResponse(registered.Evidence, record.Outcome, record.ExitCode, record.Commit);
        }));
    }
}
