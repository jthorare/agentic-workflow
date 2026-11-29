using Aw.Kernel.Testing;
using Aw.Meta.Core.Ports;
using Aw.Meta.Infrastructure.Files;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Adapters;

namespace Aw.Meta.Tests.Ports;

[Lane(TestLane.Integration)]
public sealed class FileRetryGuardFilesContractTests : RetryGuardFilesContract, IDisposable
{
    private readonly TempDirectory _dir = new();

    protected override (IRetryGuardFiles Files, Action<string, string> Put) Create() =>
        (new FileRetryGuardFiles(Path.Combine(_dir.Path, "retry-guard")), (session, text) =>
        {
            _ = Directory.CreateDirectory(Path.Combine(_dir.Path, "retry-guard"));
            File.WriteAllText(Path.Combine(_dir.Path, "retry-guard", session + ".json"), text);
        }
    );

    public void Dispose() => _dir.Dispose();
}
