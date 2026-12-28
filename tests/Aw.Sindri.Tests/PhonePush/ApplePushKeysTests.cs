using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.PhonePush;

namespace Aw.Sindri.Tests.PhonePush;

/// <summary>The mode that counts is that of the file that is read, not of what the path names a moment later.</summary>
[Lane(TestLane.Integration)]
public sealed class ApplePushKeysTests : IDisposable
{
    private readonly PushFolder _folder = new();

    private string KeyPath => Path.Combine(_folder.Folder, ApplePushKeys.KeyFile);

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void A_file_others_can_read_is_refused_also_when_the_path_looks_right()
    {
        var other = Path.Combine(_folder.Folder, "other");
        File.Copy(KeyPath, other);
        _folder.Mode("other", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);

        var read = new ApplePushKeys(_folder.Folder, _ => File.OpenHandle(other)).Read();

        Assert.Null(read.Key);
        Assert.NotNull(read.Problem);
    }

    [Fact]
    public void The_key_is_read_from_the_file_that_was_checked()
    {
        var pem = File.ReadAllText(KeyPath);

        var read = new ApplePushKeys(_folder.Folder, path =>
        {
            var handle = File.OpenHandle(path, share: FileShare.Read | FileShare.Delete);
            File.Delete(path);
            _folder.Write(ApplePushKeys.KeyFile, "not a key");
            return handle;
        }).Read();

        Assert.Equal(pem, read.Key?.Pem);
    }

    [Fact]
    public void A_key_file_that_is_a_link_is_refused()
    {
        var target = Path.Combine(_folder.Folder, "elsewhere.p8");
        File.Move(KeyPath, target);
        _ = File.CreateSymbolicLink(KeyPath, target);

        var read = _folder.Keys.Read();

        Assert.Null(read.Key);
        Assert.NotNull(read.Problem);
    }
}
