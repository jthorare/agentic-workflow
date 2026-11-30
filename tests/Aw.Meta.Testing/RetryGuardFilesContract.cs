using Aw.Meta.Core;
using Aw.Meta.Core.Ports;
using Xunit;

namespace Aw.Meta.Testing;

/// <summary>The IRetryGuardFiles contract, run against the in-memory fake and the file adapter.</summary>
public abstract class RetryGuardFilesContract
{
    /// <summary>A fresh store plus a way to write a session's state file.</summary>
    /// <returns>The store and the writer (session, text).</returns>
    protected abstract (IRetryGuardFiles Files, Action<string, string> Put) Create();

    /// <summary>Makes one session's state file exist and fail every read (a file the process may not open, a broken disk).</summary>
    /// <param name="files">The store <see cref="Create"/> returned.</param>
    /// <param name="session">The session id.</param>
    protected abstract void Break(IRetryGuardFiles files, string session);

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

    /// <summary>An id the hooks never write a file for (empty, or starting with a dot) reads as null, even when a file with that name is there.</summary>
    /// <param name="session">The session id.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("")]
    [InlineData(".hidden")]
    [InlineData("..")]
    public async Task An_id_the_hooks_never_write_reads_as_null_even_when_a_file_is_there(string session)
    {
        var (files, put) = Create();
        put(session, "{\"version\":1}");

        var read = await files.Read(session, CancellationToken.None);

        Expect.That(read.IsSuccess && read.Value is null, "null");
    }

    /// <summary>An id that names a path (a slash or a backslash) reads as null.</summary>
    /// <param name="session">The session id.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("a/b")]
    [InlineData("../s-1")]
    [InlineData("a\\b")]
    public async Task An_id_that_names_a_path_reads_as_null(string session)
    {
        var (files, put) = Create();
        put("s-1", "{\"version\":1}");

        var read = await files.Read(session, CancellationToken.None);

        Expect.That(read.IsSuccess && read.Value is null, "null");
    }

    /// <summary>A file that is there and cannot be read is AW-META-013, not a missing file, and other sessions still read.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_file_that_cannot_be_read_is_an_error_not_a_missing_file()
    {
        var (files, put) = Create();
        put("s-ok", "{\"version\":1}");
        Break(files, "s-broken");

        var broken = await files.Read("s-broken", CancellationToken.None);
        var ok = await files.Read("s-ok", CancellationToken.None);

        Expect.That(broken.IsError && broken.Error.Code == MetaErrors.LogUnreadable.Code, "the unreadable file is AW-META-013");
        Expect.That(ok.IsSuccess && ok.Value == "{\"version\":1}", "another session still reads");
    }
}
