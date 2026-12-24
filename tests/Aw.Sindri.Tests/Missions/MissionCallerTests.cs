using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.Missions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Missions;

/// <summary>
/// Approve, resume and cancel are the owner's. The authorization table lets an agent session run them, so the service refuses. The service would let a paired phone through;
/// no phone reaches it until the remote scope lists a mission route.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class MissionCallerTests
{
    private const string Mission = "msn_00000000000000000000000001";

    public static TheoryData<string> Owner => ["human", "terminal", "phone"];

    public static TheoryData<string> Others => ["session", "launched", "mate", "service", "pairing", "none"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory, MemberData(nameof(Owner))]
    public async Task The_owner_reaches_approve_resume_and_cancel(string who)
    {
        foreach (var code in await Codes(Caller(who)))
        {
            Assert.Equal(SindriErrors.MissionsNotBuilt.Code, code);
        }
    }

    [Theory, MemberData(nameof(Others))]
    public async Task Nobody_else_approves_resumes_or_cancels(string who)
    {
        foreach (var code in await Codes(Caller(who)))
        {
            Assert.Equal(SindriErrors.MissionOwnersOnly.Code, code);
        }
    }

    private static async Task<string[]> Codes(CallerContext? caller)
    {
        var callers = new FixedCallerContextAccessor(caller);
        return
        [
            await Code(new ApproveMissionRequest(Mission, 1), callers),
            await Code(new ResumeMissionRequest(Mission, 1), callers),
            await Code(new CancelMissionRequest(Mission, 1), callers),
        ];
    }

    private static async Task<string> Code<TRequest>(TRequest request, ICallerContextAccessor callers)
        where TRequest : notnull, ICommand<MissionResponse>
    {
        IService<TRequest, MissionResponse> service = new UnbuiltOwnerMissionService<TRequest, MissionResponse>(callers);
        return (await service.Handle(request, Token)).Error.Code;
    }

    private static CallerContext? Caller(string who) => who switch
    {
        "human" => A.Caller().Human().Client(ClientLabel.Ui).Build(),
        "terminal" => A.Caller().AtTerminal().Client(ClientLabel.Cli).Build(),
        "phone" => CallerContext.Remote(DeviceId.From("dev_" + new string('0', 32)), new SequentialIdGenerator()),
        "session" => A.Caller().Session().Client(ClientLabel.Mcp).Build() with { HoldsHomeToken = true },
        "launched" => A.Caller().Launched().Build(),
        "mate" => A.Caller().Mate().Build(),
        "service" => A.Caller().Service("host").Build(),
        "pairing" => CallerContext.Remote(device: null, new SequentialIdGenerator()),
        _ => null,
    };
}
