using Aw.Kernel.Testing;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>The contract over the files in Sindri's folder.</summary>
[Lane(TestLane.Integration)]
public sealed class FileProofBaselinesContractTests : ProofBaselinesContract, IDisposable
{
    private readonly TempHome _home = new();
    private readonly List<string> _folders = [];

    public void Dispose()
    {
        foreach (var folder in _folders.Where(Directory.Exists))
        {
            if (!OperatingSystem.IsWindows())
            {
                // why: the copy is read-only, and a file can't be removed from such a folder
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        _home.Dispose();
    }

    protected override IProofBaselines Create() => new FileProofBaselines(new FakeSindriHome(_home.Path));

    protected override string NewFolder()
    {
        _folders.Add(Path.Combine(_home.Path, Path.GetRandomFileName()));
        return _folders[^1];
    }
}
