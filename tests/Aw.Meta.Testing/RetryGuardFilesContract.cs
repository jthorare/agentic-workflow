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

    /// <summary>Writes one producer's problem feed file of a session; null text makes the file exist and fail every read.</summary>
    /// <param name="files">The store <see cref="Create"/> returned.</param>
    /// <param name="producer">The producer's folder name.</param>
    /// <param name="session">The session id.</param>
    /// <param name="text">The file's text, or null for a file that cannot be read.</param>
    protected abstract void PutFeed(IRetryGuardFiles files, string producer, string session, string? text);

    /// <summary>A session with no feed file reads as an empty list.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_session_with_no_feed_file_reads_as_an_empty_list()
    {
        var (files, _) = Create();
        PutFeed(files, "context-guard", "s-other", "{}");

        var read = await files.ReadFeeds("s-none", CancellationToken.None);

        Expect.That(read.IsSuccess && read.Value.Count == 0, "empty");
    }

    /// <summary>Each producer's file of the session comes back under its producer name, in name order, and other sessions' files stay out.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Each_producers_feed_file_of_the_session_comes_back_by_producer()
    {
        var (files, _) = Create();
        PutFeed(files, "zeta", "s-1", "{\"z\":1}");
        PutFeed(files, "context-guard", "s-1", "{\"c\":1}");
        PutFeed(files, "context-guard", "s-2", "{\"c\":2}");

        var read = await files.ReadFeeds("s-1", CancellationToken.None);

        Expect.That(read.IsSuccess && string.Join('|', read.Value.Select(static f => f.Producer + "=" + f.Text)) == "context-guard={\"c\":1}|zeta={\"z\":1}", "two files by producer");
    }

    /// <summary>A feed file that is there and cannot be read comes back with null text, and the other producers still read.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_feed_file_that_cannot_be_read_comes_back_with_null_text()
    {
        var (files, _) = Create();
        PutFeed(files, "bad", "s-1", text: null);
        PutFeed(files, "good", "s-1", "{}");

        var read = await files.ReadFeeds("s-1", CancellationToken.None);

        Expect.That(read.IsSuccess && read.Value.Count == 2 && read.Value[0].Producer == "bad" && read.Value[0].Text is null && read.Value[1].Text == "{}", "bad null, good text");
    }

    /// <summary>A session id that names a path reads no feed file.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_session_id_that_names_a_path_reads_no_feed_file()
    {
        var (files, _) = Create();
        PutFeed(files, "context-guard", "s-1", "{}");

        var read = await files.ReadFeeds("../context-guard/s-1", CancellationToken.None);

        Expect.That(read.IsSuccess && read.Value.Count == 0, "empty");
    }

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
