using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Issue 6762: a repo reached through a link is the same folder as the one the link leads to.</summary>
[Lane(TestLane.Integration)]
public sealed class WorkFoldersTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aw-folders-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void A_folder_behind_a_link_is_the_same_folder_also_when_it_is_gone()
    {
        var real = Directory.CreateDirectory(Path.Combine(_root, "real")).FullName;
        var link = Directory.CreateSymbolicLink(Path.Combine(_root, "link"), real).FullName;
        var folders = new WorkFolders();

        Assert.True(folders.Same(link + "/wf-1", real + "/wf-1/"));
        Assert.False(folders.Same(link + "/wf-1", real + "/wf-2"));
        Assert.False(folders.Same("wf-1", "wf-1"));
    }
}
