using Aw.Kernel.Testing;
using Aw.Sindri.Core.WaitingNotices;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Notifications;
using Aw.Sindri.Testing.WaitingNotice;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.WaitingNotice;

[Lane(TestLane.Integration)]
public sealed class FileWaitingMarksContractTests : WaitingMarksContract, IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    protected override IWaitingMarks Create() => new FileWaitingMarks(new SindriSettings(_home.Path, System.IO.Path.Combine(_home.Path, "profile.yaml")));
}
