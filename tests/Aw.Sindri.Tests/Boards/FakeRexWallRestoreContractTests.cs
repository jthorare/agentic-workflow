using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The restore contract over the in-memory fake (issue 5537).</summary>
[Trait("Lane", "unit")]
public sealed class FakeRexWallRestoreContractTests : RexWallRestoreContract
{
    /// <inheritdoc/>
    protected override IRexWallRestore Create(string? blockSession) => new FakeRexWallRestore().With(Move.Block, blockSession);
}
