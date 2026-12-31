using Aw.Workshop.Core;
using Aw.Workshop.Testing;

namespace Aw.Workshop.Tests;

[Trait("Lane", "unit")]
public sealed class FakeWorkshopOriginsTests : WorkshopOriginsContract
{
    protected override IWorkshopOrigins Create() => new FakeWorkshopOrigins();
}
