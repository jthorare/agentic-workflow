using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Instructions;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.Instructions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Instructions;

/// <summary>Who may write a standing text: the owner at this computer or on a paired device, with optional expectedSha256 concurrency.</summary>
public sealed class StandingInstructionsWriterTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory, Trait("Lane", "unit")]
    [InlineData("session")]
    [InlineData("mate")]
    [InlineData("unpaired")]
    public async Task Only_the_owner_or_a_paired_device_writes_a_text(string who)
    {
        var callers = new FixedCallerContextAccessor(who switch
        {
            "session" => A.Caller().Session().Build(),
            "mate" => A.Caller().Mate().Build(),
            _ => A.Caller().Build() with { Class = CallerClass.RemoteHuman },
        });
        var store = new FakeStandingInstructions();

        var written = await new SetStandingInstructionsService(callers, views: null!, store).Handle(new SetStandingInstructionsRequest("x"), Token);   // why: a refused caller reaches no view

        Assert.Equal(SindriErrors.AuthRefused.Code, written.Error.Code);
        Assert.Equal(string.Empty, (await store.Read(board: null, Token)).Value.All);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_paired_device_writes_with_matching_expectedSha256_and_gets_409_on_mismatch()
    {
        var paired = CallerContext.Remote(DeviceId.From("dev_" + new string('1', 32)), new SequentialIdGenerator());
        var callers = new FixedCallerContextAccessor(paired);
        var store = new FakeStandingInstructions();
        _ = await store.Write(board: null, "Original rules.", Token);
        var service = new SetStandingInstructionsService(callers, views: null!, store);

        var conflict = await service.Handle(new SetStandingInstructionsRequest("Edited.", ExpectedSha256: StandingTexts.Sha256("Stale.")), Token);
        Assert.Equal(SindriErrors.InstructionsConflict.Code, conflict.Error.Code);
        Assert.Equal("Original rules.", (await store.Read(board: null, Token)).Value.All);

        var ok = await service.Handle(new SetStandingInstructionsRequest("Edited.", ExpectedSha256: StandingTexts.Sha256("Original rules.")), Token);
        Assert.True(ok.IsSuccess, ok.IsError ? ok.Error.ToString() : null);
        Assert.Equal("Edited.", (await store.Read(board: null, Token)).Value.All);
    }
}
