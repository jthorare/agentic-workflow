using Aw.Kernel.Testing;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Testing.Messages;

namespace Aw.Sindri.Tests.Messages;

/// <summary>The fake Slack client holds to <see cref="SlackClientContract"/>.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeSlackClientContractTests : SlackClientContract
{
    protected override ISlackClient Create() => new FakeSlackClient().Knows(KnownToken, Known);
}
