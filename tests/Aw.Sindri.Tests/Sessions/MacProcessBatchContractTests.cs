using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The macOS table passes the batch contract over what lsof prints for two processes and one that is gone.</summary>
[Lane(TestLane.Unit)]
public sealed class MacProcessBatchContractTests : ProcessBatchContract
{
    protected override IProcessBatch Create() => new MacProcessTable(new TwoProcesses(), new PlantedMacArguments(), ownUid: 501, TimeProvider.System);

    private sealed class TwoProcesses : IMacTools
    {
        public string? Run(string tool, IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
            arguments.Contains("cwd", StringComparer.Ordinal)
                ? $"p{First}\nfcwd\nn{Folder}\np{Second}\nfcwd\nn{OtherFolder}\n"
                : $"p{First}\nf3\ntREG\nd0x1\nn{File}\np{Second}\nf3\ntREG\nd0x1\nn{OtherFile}\n";
    }
}
