using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Lets another agent or model go on as the Mate because its owner asked (issue 5696). What can't run is refused before anything stops. While the Mate answers, the
/// switch is written down and <see cref="MateSwitcher"/> does it once the answer ends; otherwise it runs now, to its end, like a restart (<see cref="RestartMateRun"/>).
/// </summary>
[AwUngatedCommand]
internal sealed class SwitchMateService(
    MateSwitcher switcher,
    MateAgents agents,
    MateRunner runner,
    MateSight sight,
    ICallerContextAccessor callers,
    RestartMateRun run) : IService<SwitchMateRequest, MateStatus>
{
    private const string Refused = "only the owner changes the Mate's agent";

    public async ValueTask<Result<MateStatus>> Handle(SwitchMateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller || !OwnerCaller.IsPerson(caller))
        {
            return SindriErrors.AuthRefused.With(Refused);
        }

        if (!await run.Turn(cancellationToken).ConfigureAwait(false))
        {
            return run.For(caller, SindriErrors.MateStartFailed.With("an earlier start has not ended yet"));
        }

        return await SwitchUnderGate(caller, request, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<MateStatus>> SwitchUnderGate(CallerContext caller, SwitchMateRequest request, CancellationToken cancellationToken)
    {
        var isMine = true;   // the turn; the switch takes it over and gives it back when its work ends, which may be after the answer
        try
        {
            var record = runner.Last() ?? new MateRecord(Wanted: false);
            var session = sight.Seen();
            if (session is not null)
            {
                record = record with { Agent = session.Ref.Provider, Conversation = session.Ref.Id };
            }

            var choice = await agents.Check(request, record, cancellationToken).ConfigureAwait(false);
            if (choice.IsError)
            {
                return choice.Error;
            }

            if (session?.State == SessionState.Running && await runner.LiveStatus(cancellationToken).ConfigureAwait(false) is { } live)
            {
                return run.For(caller, switcher.Queue(record, choice.Value, live));
            }

            cancellationToken.ThrowIfCancellationRequested();
            isMine = false;
            return run.For(caller, await run.ToTheEnd(ending => Now(record, choice.Value, ending)).ConfigureAwait(false));
        }
        finally
        {
            if (isMine)
            {
                _ = MateStartGate.One.Release();
            }
        }
    }

    private async ValueTask<Result<MateStatus>> Now(MateRecord record, MateChoice choice, CancellationToken cancellationToken)
    {
        try
        {
            return await switcher.Asked(record, choice, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = MateStartGate.One.Release();
        }
    }
}
