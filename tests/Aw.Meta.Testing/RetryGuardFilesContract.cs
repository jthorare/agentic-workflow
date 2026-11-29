using Aw.Meta.Core.Ports;
using Xunit;

namespace Aw.Meta.Testing;

/// <summary>The IRetryGuardFiles contract, run against the in-memory fake and the file adapter.</summary>
public abstract class RetryGuardFilesContract
{
    /// <summary>A fresh store plus a way to write a session's state file.</summary>
    /// <returns>The store and the writer (session, text).</returns>
    protected abstract (IRetryGuardFiles Files, Action<string, string> Put) Create();

    /// <summary>A session with no file reads as null.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_session_with_no_file_reads_as_null()
    {
        var (files, _) = Create();

        var read = await files.Read("s-none", CancellationToken.None);

        Expect.That(read.IsSuccess && read.Value is null, "null");
    }

    /// <summary>A written file reads back as the same text, and each session has its own.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_written_file_reads_back_as_the_same_text_per_session()
    {
        var (files, put) = Create();
        put("s-1", "{\"version\":1}");
        put("s-2", "garbage");

        var one = await files.Read("s-1", CancellationToken.None);
        var two = await files.Read("s-2", CancellationToken.None);

        Expect.That(one.IsSuccess && one.Value == "{\"version\":1}", "s-1 text");
        Expect.That(two.IsSuccess && two.Value == "garbage", "s-2 text");
    }
}
