using Aw.Architecture.Tests.Fixtures.ContractSuite.Core;

namespace Aw.Architecture.Tests.Fixtures.ContractSuite.Infrastructure;

internal sealed class SqlStored : IStored
{
    public string Name => "stored";
}
