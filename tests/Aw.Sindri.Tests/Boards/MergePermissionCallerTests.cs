using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Catalog;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Seam B: a merge permission is the owner's. An agent session, the home Mate and a paired phone are refused on both routes' services.</summary>
public sealed class MergePermissionCallerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory, Trait("Lane", "unit")]
    [InlineData("SetBoardMergePermission")]
    [InlineData("SetCardMergePermission")]
    public void The_command_list_names_only_the_owner_for_a_permission(string action) =>
        Assert.Equal(["human+terminal", "human"], Authorization.CallersFor(BoardRows.All.Single(r => string.Equals(r.Action.Value, action, StringComparison.Ordinal))));

    [Theory, Trait("Lane", "unit")]
    [InlineData("session")]
    [InlineData("mate")]
    [InlineData("phone")]
    public async Task Only_the_owner_reaches_a_permission(string who)
    {
        var callers = new FixedCallerContextAccessor(who switch
        {
            "session" => A.Caller().Session().Build(),
            "mate" => A.Caller().Build() with { IsMate = true, HoldsHomeToken = true },
            _ => A.Caller().Build() with { Class = CallerClass.RemoteHuman },
        });

        var board = await new SetBoardMergePermissionService(callers).Handle(new SetBoardMergePermissionRequest("brd-1", BoardMergeRule.Alone), Token);
        var card = await new SetCardMergePermissionService(callers).Handle(new SetCardMergePermissionRequest("crd-1", CardMergeRule.Alone), Token);

        Assert.Equal((SindriErrors.AuthRefused.Code, SindriErrors.AuthRefused.Code), (board.Error.Code, card.Error.Code));
    }
}
