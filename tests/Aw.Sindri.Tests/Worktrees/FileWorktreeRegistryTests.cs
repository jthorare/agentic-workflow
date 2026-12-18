using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Testing.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// Issue #5476: only a missing registry file is empty. A damaged or unreadable file, or one missing its 'worktrees' array ('{}'), must never be overwritten by Add or Remove (refused with SND-WT-009 naming the file), and '{}' must never throw on read.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class FileWorktreeRegistryTests : WorktreeRegistryContract, IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("aw-wt-reg-").FullName;
    private readonly List<FileWorktreeRegistry> _registries = [];

    private string RegistryPath => Path.Combine(_dir, "worktrees", "registry.json");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override (IWorktreeRegistry Registry, string Path, Action Damage, Action Restore) CreateRegistry()
    {
        var registry = new FileWorktreeRegistry(RegistryPath);
        _registries.Add(registry);
        byte[]? saved = null;
        void Damage()
        {
            saved = File.Exists(RegistryPath) ? File.ReadAllBytes(RegistryPath) : null;
            _ = Directory.CreateDirectory(Path.Combine(_dir, "worktrees"));
            File.WriteAllBytes(RegistryPath, Encoding.UTF8.GetBytes("{ not json"));
        }

        void Restore()
        {
            if (saved is not null)
            {
                File.WriteAllBytes(RegistryPath, saved);
            }
        }

        return (registry, RegistryPath, Damage, Restore);
    }

    public void Dispose()
    {
        foreach (var registry in _registries)
        {
            registry.Dispose();
        }

        if (!OperatingSystem.IsWindows() && File.Exists(RegistryPath))
        {
            File.SetUnixFileMode(RegistryPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private byte[] WriteRaw(string text)
    {
        _ = Directory.CreateDirectory(Path.Combine(_dir, "worktrees"));
        var bytes = Encoding.UTF8.GetBytes(text);
        File.WriteAllBytes(RegistryPath, bytes);
        return bytes;
    }

    [Fact]
    public async Task Remove_on_a_missing_file_does_not_create_registry_file()
    {
        using var registry = new FileWorktreeRegistry(RegistryPath);

        Assert.True((await registry.Remove(Sample(), Token)).IsSuccess);

        Assert.False(File.Exists(RegistryPath));
        Assert.Null(await registry.Known(Token));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"worktrees": null}""")]
    [InlineData("""{"worktrees": [null]}""")]
    public async Task Damaged_or_shape_missing_file_reads_without_throwing_and_refuses_writes_without_changing_bytes(string raw)
    {
        var original = WriteRaw(raw);
        using var registry = new FileWorktreeRegistry(RegistryPath);
        var item = Sample();

        Assert.Null(await registry.Known(Token));
        Assert.Empty(await registry.List(Token));

        var preflight = await registry.ReadForWrite(Token);
        Assert.True(preflight.IsError);
        Assert.Equal(SindriErrors.WorktreeRegistryUnusable.Code, preflight.Error.Code);
        Assert.Contains(RegistryPath, preflight.Error.Message, StringComparison.Ordinal);

        var add = await registry.Add(item, Token);
        Assert.True(add.IsError);
        Assert.Equal(SindriErrors.WorktreeRegistryUnusable.Code, add.Error.Code);
        Assert.Contains(RegistryPath, add.Error.Message, StringComparison.Ordinal);
        Assert.Equal(original, await File.ReadAllBytesAsync(RegistryPath, Token));

        var remove = await registry.Remove(item, Token);
        Assert.True(remove.IsError);
        Assert.Equal(SindriErrors.WorktreeRegistryUnusable.Code, remove.Error.Code);
        Assert.Contains(RegistryPath, remove.Error.Message, StringComparison.Ordinal);
        Assert.Equal(original, await File.ReadAllBytesAsync(RegistryPath, Token));
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Unreadable_file_refuses_writes_without_changing_bytes()
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "root ignores file permissions");
        using var registry = new FileWorktreeRegistry(RegistryPath);
        var kept = Sample();
        Assert.True((await registry.Add(kept, Token)).IsSuccess);
        var original = await File.ReadAllBytesAsync(RegistryPath, Token);
        File.SetUnixFileMode(RegistryPath, UnixFileMode.None);
        try
        {
            Assert.Null(await registry.Known(Token));
            Assert.Empty(await registry.List(Token));

            var preflight = await registry.ReadForWrite(Token);
            Assert.True(preflight.IsError);
            Assert.Equal(SindriErrors.WorktreeRegistryUnusable.Code, preflight.Error.Code);
            Assert.Contains(RegistryPath, preflight.Error.Message, StringComparison.Ordinal);

            var add = await registry.Add(Sample("wt_fedcba987654", "feat/y"), Token);
            Assert.True(add.IsError);
            Assert.Equal(SindriErrors.WorktreeRegistryUnusable.Code, add.Error.Code);
            Assert.Contains(RegistryPath, add.Error.Message, StringComparison.Ordinal);

            var remove = await registry.Remove(kept, Token);
            Assert.True(remove.IsError);
            Assert.Equal(SindriErrors.WorktreeRegistryUnusable.Code, remove.Error.Code);
            Assert.Contains(RegistryPath, remove.Error.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.SetUnixFileMode(RegistryPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        Assert.Equal(original, await File.ReadAllBytesAsync(RegistryPath, Token));
        Assert.Equal([kept], await registry.Known(Token));
    }
}
