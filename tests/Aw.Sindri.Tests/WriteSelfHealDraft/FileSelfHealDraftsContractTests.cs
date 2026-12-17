using Aw.Kernel.Testing;
using Aw.Sindri.Core.Health;
using Aw.Sindri.Infrastructure.Health;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.WriteSelfHealDraft;

[Lane(TestLane.Integration)]
public sealed class FileSelfHealDraftsContractTests : SelfHealDraftsContract, IDisposable
{
    private const UnixFileMode OwnerFolder = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly TempHome _home = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Folder => Path.Combine(_home.Path, "self-heal", "drafts");

    protected override ISelfHealDrafts Drafts => new FileSelfHealDrafts(Folder);

    public void Dispose() => _home.Dispose();

    protected override string? Read(string name) => File.Exists(Path.Combine(Folder, name)) ? File.ReadAllText(Path.Combine(Folder, name)) : null;

    [Fact]
    public async Task The_draft_is_owner_only()
    {
        var saved = await Drafts.Save("a.md", "x", Ct);

        if (!OperatingSystem.IsWindows())   // Unix modes only
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(saved.Value.Path));
            Assert.Equal(OwnerFolder, File.GetUnixFileMode(Folder));
        }
    }

    [Fact]
    public async Task The_newest_time_is_the_latest_files_write_time()
    {
        var older = await Drafts.Save(DraftA, "one\n", Ct);
        var newer = await Drafts.Save(DraftB, "two\n", Ct);
        File.SetLastWriteTimeUtc(older.Value.Path, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(newer.Value.Path, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));

        var status = await Drafts.Status(Ct);

        Assert.Equal((2, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), Folder), (status.Count, status.NewestAt, status.Folder));
    }

    [Fact]
    public async Task A_draft_deleted_after_it_was_listed_is_not_counted()
    {
        var kept = await Drafts.Save(DraftA, "one\n", Ct);
        FileInfo[] listed = [new(kept.Value.Path), new(Path.Combine(Folder, DraftB))];   // the second one is gone by the time its date is read

        var both = FileSelfHealDrafts.Count(listed, Folder, Ct);
        var gone = FileSelfHealDrafts.Count(listed[1..], Folder, Ct);

        Assert.Equal(1, both.Count);
        Assert.Equal((0, null), (gone.Count, gone.NewestAt));   // a missing file's date reads as the year 1601
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_folder_that_cannot_be_listed_is_unreadable_not_an_error()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess, "needs folder permissions and a user they apply to");
        _ = await Drafts.Save(DraftA, "one\n", Ct);
        File.SetUnixFileMode(Folder, UnixFileMode.None);
        try
        {
            var status = await Drafts.Status(Ct);

            Assert.Equal((0, null, true, Folder), (status.Count, status.NewestAt, status.Unreadable, status.Folder));
        }
        finally
        {
            File.SetUnixFileMode(Folder, OwnerFolder);   // so the temp home can be removed
        }
    }
}
