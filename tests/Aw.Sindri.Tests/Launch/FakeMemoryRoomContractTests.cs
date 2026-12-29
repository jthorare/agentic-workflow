using Aw.Sindri.Core.Launch;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Launch;

public sealed class FakeMemoryRoomContractTests : MemoryRoomContract
{
    protected override IMemoryRoom Room(bool low) => new FakeMemoryRoom { Low = low ? MemoryWaits.Sentence + "1 GB available, 2 GB needed." : null };
}
