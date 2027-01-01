using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The in-memory batch passes the same contract as the macOS one.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeProcessBatchContractTests : ProcessBatchContract
{
    protected override IProcessBatch Create() => new FakeProcessBatch(new FakeProcessTable()
        .With(SessionData.Proc(First, 1, "codex"), cwd: Folder, files: [File])
        .With(SessionData.Proc(Second, 1, "codex"), cwd: OtherFolder, files: [OtherFile]));
}
