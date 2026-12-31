using Aw.Kernel;
using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Sessions.Http;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Host.Commands.SessionWrap;
using Resources = Aw.Sindri.Contracts.Resources.Http;

namespace Aw.Sindri.Host.Commands;

/// <summary>The wrap's calls over the CLI's control plane client: the heartbeat and exit routes, each with the launch's proof in its header.</summary>
/// <param name="client">The client.</param>
internal sealed class ControlPlaneWrapCalls(ControlPlaneClient client) : IWrapCalls
{
    public async ValueTask<Result<Unit>> Heartbeat(LaunchId launch, LaunchSecret proof, SessionId? session, CancellationToken cancellationToken)
    {
        var sent = await client.PostProven<SessionHeartbeatBody, SessionHeartbeatResponse>($"/sindri/sessions/{launch.Value}/heartbeat",
            new SessionHeartbeatBody(Session(session)), proof.Value, cancellationToken).ConfigureAwait(false);
        return sent.IsError ? sent.Error : Unit.Value;
    }

    public ValueTask<bool> ServeAnswers(CancellationToken cancellationToken) => new(client.Answers(cancellationToken));

    public async ValueTask<Result<Unit>> Exit(LaunchId launch, LaunchSecret proof, WrapExit ended, CancellationToken cancellationToken)
    {
        var sent = await client.PostProven<SessionExitBody, SessionExitResponse>($"/sindri/sessions/{launch.Value}/exit",
            new SessionExitBody(ended.ExitCode, Session(ended.Session), Limit(ended.Limit)), proof.Value, cancellationToken).ConfigureAwait(false);
        return sent.IsError ? sent.Error : Unit.Value;
    }

    public async ValueTask<Result<bool>> Suspended(LaunchId launch, LaunchSecret proof, CancellationToken cancellationToken)
    {
        var asked = await client.GetProven<RunSuspensionView>($"/sindri/launches/{launch.Value}/suspended", proof.Value, cancellationToken).ConfigureAwait(false);
        return asked.IsError ? asked.Error : asked.Value.Value.Suspended;
    }

    public async ValueTask<Result<Unit>> LimitHit(LaunchId launch, LaunchSecret proof, LimitHitKind kind, long peak, CancellationToken cancellationToken)
    {
        var sent = await client.PostProven<Resources.LimitHitBody, Resources.RecordLimitHitResponse>($"/sindri/launches/{launch.Value}/limit-hit",
            new Resources.LimitHitBody((Resources.LimitHitKind)kind, peak), proof.Value, cancellationToken).ConfigureAwait(false);
        return sent.IsError ? sent.Error : Unit.Value;
    }

    private static Contracts.Ids.SessionId? Session(SessionId? id) =>
        id is { } value ? Contracts.Ids.SessionId.From(value.Value) : null;

    private static Resources.LimitEnd? Limit(LimitEnd? limit) =>
        limit is null ? null : new((Resources.LimitKind)limit.Kind, limit.Limit, limit.Peak,
            limit.Peaks is { } p ? new Resources.LimitPeaks(p.MemoryBytes, p.CpuPercent, p.Tasks, p.WallSeconds) : null);
}
