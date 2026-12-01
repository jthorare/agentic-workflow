using Aw.Kernel.Testing;
using Aw.Meta.Core.Ports;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Ports;

[Lane(TestLane.Unit)]
public sealed class InMemoryRetryGuardFilesContractTests : RetryGuardFilesContract
{
    protected override (IRetryGuardFiles Files, Action<string, string> Put) Create()
    {
        var fake = new InMemoryRetryGuardFiles();
        return (fake, fake.Put);
    }

    protected override void PutFeed(IRetryGuardFiles files, string producer, string session, string? text) => ((InMemoryRetryGuardFiles)files).PutFeed(producer, session, text);

    protected override void Break(IRetryGuardFiles files, string session) => ((InMemoryRetryGuardFiles)files).Break(session);
}
