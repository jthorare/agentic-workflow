using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Commands.Authorization;

/// <summary>An agent session may run what the owner may; a service and a call with no caller may not.</summary>
[Lane(TestLane.Unit)]
public sealed class OwnerCallerTests
{
    private readonly AsyncLocalCallerContextAccessor _callers = new(new SequentialIdGenerator());

    [Fact]
    public void A_person_and_a_session_pass_and_a_service_or_no_caller_is_refused()
    {
        Assert.Equal(SindriErrors.AuthRefused.Code, OwnerCaller.Refusal(_callers, "Restarting Sindri")?.Code);

        foreach (var (caller, refused) in new[] { (A.Caller().Human().Build(), false), (A.Caller().Session().Build(), false), (A.Caller().Launched().Build(), false), (A.Caller().Service("setup").Build(), true) })
        {
            using var scope = _callers.Enter(caller);
            Assert.Equal(refused, OwnerCaller.Refusal(_callers, "Restarting Sindri") is not null);
        }
    }
}
