using Aw.Kernel;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Tests;

public sealed class RemoteLinkErrorsTests
{
    [Fact, Trait("Lane", "unit")]
    public void The_catalogue_is_valid() => Assert.True(ErrorCatalogue.Validate(RemoteLinkErrors.All).IsSuccess);
}
