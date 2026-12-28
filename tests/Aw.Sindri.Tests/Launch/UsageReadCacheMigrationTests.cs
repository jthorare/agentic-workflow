using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch.Usage;

namespace Aw.Sindri.Tests.Launch;

public sealed class UsageReadCacheMigrationTests
{
    [Fact]
    [Trait("Lane", "integration")]
    public void Load_QuarantinesCorruptDb_InsteadOfDeleting()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"usage-cache-{RealTime.NewGuid():N}");
        Directory.CreateDirectory(dir);
        var dbPath = Path.Combine(dir, "codex.db");
        File.WriteAllText(dbPath, "not-a-sqlite-db");

        var cache = new UsageReadCache(dir);
        var loaded = cache.Load("codex");

        Assert.Empty(loaded);
        Assert.False(File.Exists(dbPath));
        Assert.NotEmpty(Directory.GetFiles(dir, "codex.db.corrupt.*"));
    }
}
