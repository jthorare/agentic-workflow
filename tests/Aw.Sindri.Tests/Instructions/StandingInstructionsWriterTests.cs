using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.Instructions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Instructions;

/// <summary>Who may write a standing text: the owner in person, and nobody else.</summary>
public sealed class StandingInstructionsWriterTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory, Trait("Lane", "unit")]
    [InlineData("session")]
    [InlineData("mate")]
    [InlineData("phone")]
    public async Task Only_the_owner_writes_a_text(string who)
    {
        var callers = new FixedCallerContextAccessor(who switch
        {
            "session" => A.Caller().Session().Build(),
            "mate" => A.Caller().Build() with { IsMate = true, HoldsHomeToken = true },
            _ => A.Caller().Build() with { Class = CallerClass.RemoteHuman },
        });
        var store = new FakeStandingInstructions();

        var written = await new SetStandingInstructionsService(callers, views: null!, store).Handle(new SetStandingInstructionsRequest("x"), Token);   // why: a refused caller reaches no view

        Assert.Equal(SindriErrors.AuthRefused.Code, written.Error.Code);
        Assert.Equal(string.Empty, (await store.Read(board: null, Token)).Value.All);
    }
}
