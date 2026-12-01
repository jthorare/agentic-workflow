using Aw.Meta.Core.Ports;
using Xunit;

namespace Aw.Meta.Testing;

/// <summary>The IHookCostFiles contract, run against the in-memory fake and the directory adapter.</summary>
public abstract class HookCostFilesContract
{
    private const string Line = "{\"v\":1}\n";

    /// <summary>A fresh store plus a way to write a file by its name without .jsonl.</summary>
    /// <returns>The store and the writer (name, text).</returns>
    protected abstract (IHookCostFiles Files, Action<string, string> Put) Create();

    /// <summary>With nothing written, nothing is listed.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task With_nothing_written_nothing_is_listed()
    {
        var (files, _) = Create();

        var listed = await files.List(CancellationToken.None);

        Expect.That(listed.IsSuccess && listed.Value.Count == 0, "an empty list");
    }

    /// <summary>Each session is listed once and reads back its own text; the file of calls with no session is listed under _nosid.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Each_session_is_listed_and_reads_its_own_text()
    {
        var (files, put) = Create();
        put("sess-a", Line);
        put("sess-b", Line + Line);
        put("_nosid", Line + Line + Line);

        var listed = await files.List(CancellationToken.None);
        var a = await files.Read("sess-a", CancellationToken.None);
        var b = await files.Read("sess-b", CancellationToken.None);
        var none = await files.Read("_nosid", CancellationToken.None);

        Expect.That(listed.IsSuccess && listed.Value.Select(static f => f.Session).SequenceEqual(["_nosid", "sess-a", "sess-b"], StringComparer.Ordinal), "the three files, by name");
        Expect.That(a.IsSuccess && a.Value == Line, "sess-a's text");
        Expect.That(b.IsSuccess && b.Value == Line + Line, "sess-b's text");
        Expect.That(none.IsSuccess && none.Value == Line + Line + Line, "_nosid's text");
    }

    /// <summary>An empty file, and a file whose name is no session id, are neither listed nor read.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task An_empty_file_and_a_name_that_is_no_session_id_are_left_out()
    {
        var (files, put) = Create();
        put("sess-empty", string.Empty);
        put("not a session", Line);
        put("sess-ok", Line);

        var listed = await files.List(CancellationToken.None);
        var empty = await files.Read("sess-empty", CancellationToken.None);
        var odd = await files.Read("not a session", CancellationToken.None);

        Expect.That(listed.IsSuccess && listed.Value.Select(static f => f.Session).SequenceEqual(["sess-ok"], StringComparer.Ordinal), "only sess-ok");
        Expect.That(empty.IsSuccess && empty.Value is null, "the empty file reads as null");
        Expect.That(odd.IsSuccess && odd.Value is null, "the oddly named file reads as null");
    }

    /// <summary>A listed file carries its size in bytes: the budget check reads a session again only when its file grew.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_listed_file_carries_its_size_in_bytes()
    {
        var (files, put) = Create();
        put("sess-a", Line + Line);

        var listed = await files.List(CancellationToken.None);

        Expect.That(listed.IsSuccess && listed.Value.Count == 1 && listed.Value[0].Size == 2 * Line.Length, "two lines of 8 bytes");
    }

    /// <summary>A session with no file reads as null.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_session_with_no_file_reads_as_null()
    {
        var (files, _) = Create();

        var read = await files.Read("sess-none", CancellationToken.None);

        Expect.That(read.IsSuccess && read.Value is null, "null");
    }
}
