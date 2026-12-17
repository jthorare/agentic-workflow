using Aw.Kernel.Testing;
using Aw.Sindri.Core.Health;
using Aw.Sindri.Infrastructure.Health;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.WriteSelfHealDraft;

[Lane(TestLane.Integration)]
public sealed class FileSelfHealDraftsContractTests : SelfHealDraftsContract, IDisposable
{
    private readonly TempHome _home = new();

    private string Folder => Path.Combine(_home.Path, "self-heal", "drafts");

    protected override ISelfHealDrafts Drafts => new FileSelfHealDrafts(Folder);

    public void Dispose() => _home.Dispose();

    protected override string? Read(string name) => File.Exists(Path.Combine(Folder, name)) ? File.ReadAllText(Path.Combine(Folder, name)) : null;

    [Fact]
    public async Task The_draft_is_owner_only()
    {
        var saved = await Drafts.Save("a.md", "x", TestContext.Current.CancellationToken);

        if (!OperatingSystem.IsWindows())   // Unix modes only
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(saved.Value.Path));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(Folder));
        }
    }
}
