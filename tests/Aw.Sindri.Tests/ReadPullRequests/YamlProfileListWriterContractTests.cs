using Aw.Kernel.Testing;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.ReadPullRequests;

[Lane(TestLane.Integration)]
public sealed class YamlProfileListWriterContractTests : ProfileListWriterContract, IDisposable
{
    private const string Profile = "version: 1\nowner: \"o\"\ncontext:\n  sources:\n    github:\n      repos: [acme/web]\n";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aw-list-writer-contract-" + RealTime.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    protected override IProfileListWriter Create()
    {
        var path = Path.Combine(_dir, "profile.yaml");
        _ = Directory.CreateDirectory(_dir);
        File.WriteAllText(path, Profile);
        return new YamlProfileKeyWriter(new SindriSettings(_dir, path), NoProfileCache.Instance);
    }
}
