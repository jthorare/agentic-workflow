using Aw.Sindri.Host.Workshop;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Workshop.Core;
using Aw.Workshop.Testing;

namespace Aw.Sindri.Tests.Workshop;

[Trait("Lane", "integration")]
public sealed class GitWorkshopOriginsContractTests : WorkshopOriginsContract
{
    protected override IWorkshopOrigins Create() => new GitWorkshopOrigins(new ProofGit());
}
