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
        (new FileRetryGuardFiles(Path.Combine(_dir.Path, "retry-guard"), Path.Combine(_dir.Path, "problem-feed")), (session, text) =>
        {
            _ = Directory.CreateDirectory(Path.Combine(_dir.Path, "retry-guard"));
            File.WriteAllText(Path.Combine(_dir.Path, "retry-guard", session + ".json"), text);
        }
    );

    // A null text is a folder where the file should be, as Break makes it.
    protected override void PutFeed(IRetryGuardFiles files, string producer, string session, string? text)
    {
        var dir = Path.Combine(_dir.Path, "problem-feed", producer);
        _ = Directory.CreateDirectory(dir);
        if (text is null)
        {
            _ = Directory.CreateDirectory(Path.Combine(dir, session + ".json"));
        }
        else
        {
            File.WriteAllText(Path.Combine(dir, session + ".json"), text);
        }
    }

    // A folder where the file should be: opening it as a file fails with "access denied" on every OS, whoever runs the test.
    protected override void Break(IRetryGuardFiles files, string session) =>
        _ = Directory.CreateDirectory(Path.Combine(_dir.Path, "retry-guard", session + ".json"));

    public void Dispose() => _dir.Dispose();
}
