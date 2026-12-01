using Aw.Kernel.Testing;
using Aw.Meta.Core.Ports;
using Aw.Meta.Infrastructure.Files;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Adapters;

namespace Aw.Meta.Tests.Ports;

[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class DirectoryHookCostFilesContractTests : HookCostFilesContract, IDisposable
{
    private readonly TempDirectory _dir = new();

    private string Folder => Path.Combine(_dir.Path, "hook-costs");

    protected override (IHookCostFiles Files, Action<string, string> Put) Create() =>
        (new DirectoryHookCostFiles(Folder), (name, text) =>
        {
            _ = Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, name + ".jsonl"), text);
        }
    );

    [Fact]
    public async Task A_symlink_is_never_followed_and_other_files_are_left_out()
    {
        var (files, put) = Create();
        put("sess-real", "{\"v\":1}\n");
        await File.WriteAllTextAsync(Path.Combine(_dir.Path, "elsewhere"), "{\"v\":1}\n", TestContext.Current.CancellationToken);
        _ = File.CreateSymbolicLink(Path.Combine(Folder, "sess-link.jsonl"), Path.Combine(_dir.Path, "elsewhere"));
        await File.WriteAllTextAsync(Path.Combine(Folder, "sess-real.jsonl.full"), string.Empty, TestContext.Current.CancellationToken);
        _ = Directory.CreateDirectory(Path.Combine(Folder, "sess-dir.jsonl"));

        var listed = await files.List(CancellationToken.None);
        var link = await files.Read("sess-link", CancellationToken.None);

        Assert.Equal(["sess-real"], listed.Value.Select(static f => f.Session), StringComparer.Ordinal);
        Assert.True(link.IsSuccess);
        Assert.Null(link.Value);
    }

    [Fact]
    public async Task A_listed_file_carries_its_write_time()
    {
        var (files, put) = Create();
        put("sess-real", "{\"v\":1}\n");
        var written = new DateTime(2026, 11, 24, 10, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(Path.Combine(Folder, "sess-real.jsonl"), written);

        var listed = await files.List(CancellationToken.None);

        Assert.Equal(new DateTimeOffset(written), Assert.Single(listed.Value).Modified);
    }

    public void Dispose() => _dir.Dispose();
}
