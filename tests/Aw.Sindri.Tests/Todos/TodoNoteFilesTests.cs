using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Core.Todos.Note;
using Aw.Sindri.Infrastructure.Todos;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Sandbox.Bubblewrap;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Todos;

/// <summary>The note sync's files on temp folders (todo spec §4.5 Writing steps 1-5, the base): read limits, quiet wait, swap, keep, intent and base files.</summary>
public sealed class TodoNoteFilesTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aw-todo-files-").FullName;
    private readonly string _vault;
    private readonly string _note;
    private readonly FileTodoNoteFiles _files;

    public TodoNoteFilesTests()
    {
        _vault = Directory.CreateDirectory(Path.Combine(_root, "vault")).FullName;
        _note = Path.Combine(_vault, "Todo.md");
        _files = new FileTodoNoteFiles(new FakeSindriHome(Path.Combine(_root, "home")), TimeProvider.System);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private string TodoFolder => Path.Combine(_root, "home", "todo");

    [Fact, Trait("Lane", "integration")]
    public async Task A_note_reads_with_its_text_size_and_sha256()
    {
        await File.WriteAllTextAsync(_note, "- [ ] one\n", TestContext.Current.CancellationToken);

        var read = _files.Read(_note);

        Assert.Equal(("- [ ] one\n", Sha(Encoding.UTF8.GetBytes("- [ ] one\n")), 10L, false, null), (read.Text, read.Hash, read.Bytes, read.Missing, read.Problem));
    }

    [Fact, Trait("Lane", "integration")]
    public void A_missing_note_reads_as_missing()
    {
        var read = _files.Read(_note);

        Assert.Equal((null, null, 0L, true, null), (read.Text, read.Hash, read.Bytes, read.Missing, read.Problem));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_symlink_is_refused_and_not_read()
    {
        var real = Path.Combine(_root, "real.md");
        await File.WriteAllTextAsync(real, "x", TestContext.Current.CancellationToken);
        _ = File.CreateSymbolicLink(_note, real);

        var read = _files.Read(_note);

        Assert.Null(read.Text);
        Assert.NotNull(read.Problem);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_note_with_two_hard_links_is_refused()
    {
        await File.WriteAllTextAsync(_note, "x", TestContext.Current.CancellationToken);
        Assert.Equal(0, Link(_note, Path.Combine(_root, "other.md")));

        var read = _files.Read(_note);

        Assert.Null(read.Text);
        Assert.NotNull(read.Problem);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_note_over_1_MB_has_a_problem_and_no_text()
    {
        await File.WriteAllBytesAsync(_note, new byte[(1024 * 1024) + 1], TestContext.Current.CancellationToken);

        var read = _files.Read(_note);

        Assert.Equal((null, "the note is over 1 MB"), (read.Text, read.Problem));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_file_rewritten_during_the_wait_settles_only_after_the_last_write()
    {
        await File.WriteAllTextAsync(_note, "a", TestContext.Current.CancellationToken);
        var written = false;

        var (read, settled) = await ReadQuiet(TimeSpan.FromMilliseconds(400), TimeSpan.FromSeconds(10), waited =>
        {
            if (!written && waited >= TimeSpan.FromMilliseconds(150))
            {
                File.WriteAllText(_note, "b");
                written = true;
            }
        });

        Assert.Equal(("b", true), (read.Text, settled));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_file_that_keeps_changing_returns_not_settled_at_the_longest_wait()
    {
        await File.WriteAllTextAsync(_note, "0", TestContext.Current.CancellationToken);
        var writes = 0;

        var (_, settled) = await ReadQuiet(TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1), _ => File.WriteAllText(_note, (++writes).ToString(System.Globalization.CultureInfo.InvariantCulture)));

        Assert.False(settled);
    }

    // why: two real clocks raced on a slow runner (issue 5893). The clock moves only while ReadQuiet waits on it, so each write falls at a known point of the wait.
    private async Task<(NoteRead Read, bool Settled)> ReadQuiet(TimeSpan quiet, TimeSpan max, Action<TimeSpan> whileWaiting)
    {
        var clock = new SteppedClock();
        var files = new FileTodoNoteFiles(new FakeSindriHome(Path.Combine(_root, "home")), clock);
        var started = clock.GetTimestamp();
        var reading = files.ReadQuiet(_note, quiet, max, TestContext.Current.CancellationToken).AsTask();
        while (true)
        {
            var waiting = clock.Waits.WaitAsync(TestContext.Current.CancellationToken);
            if (await Task.WhenAny(reading, waiting) == reading)
            {
                return await reading;
            }

            whileWaiting(clock.GetElapsedTime(started));
            clock.Advance(clock.Due);
        }
    }

    private sealed class SteppedClock : FakeTimeProvider
    {
        public SemaphoreSlim Waits { get; } = new(0);

        public TimeSpan Due { get; private set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            Due = dueTime;
            _ = Waits.Release();
            return timer;
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Swapping_an_existing_note_puts_the_new_text_in_place_and_the_old_text_in_the_tmp_file_with_the_notes_mode()
    {
        await File.WriteAllTextAsync(_note, "old", TestContext.Current.CancellationToken);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_note, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
        }

        var swap = _files.Swap(_note, "new", _vault);

        Assert.Null(swap.Problem);
        Assert.Equal(Path.Combine(_vault, ".Todo.md.sindri-tmp"), swap.CameOut);
        Assert.Equal(("new", "old"), (await File.ReadAllTextAsync(_note, TestContext.Current.CancellationToken), await File.ReadAllTextAsync(swap.CameOut!, TestContext.Current.CancellationToken)));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead, File.GetUnixFileMode(_note));
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Swapping_a_missing_note_creates_it_and_nothing_came_out()
    {
        var swap = _files.Swap(_note, "fresh", _vault);

        Assert.Equal((null, null, "fresh"), (swap.CameOut, swap.Problem, await File.ReadAllTextAsync(_note, TestContext.Current.CancellationToken)));
        Assert.False(File.Exists(Path.Combine(_vault, ".Todo.md.sindri-tmp")));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_symlinked_folder_between_the_vault_and_the_note_refuses_the_swap_and_the_target_is_untouched()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var outside = Directory.CreateDirectory(Path.Combine(_root, "outside")).FullName;
        await File.WriteAllTextAsync(Path.Combine(outside, "Todo.md"), "old", TestContext.Current.CancellationToken);
        _ = Directory.CreateSymbolicLink(Path.Combine(_vault, "linked"), outside);

        var swap = _files.Swap(Path.Combine(_vault, "linked", "Todo.md"), "new", _vault);

        Assert.NotNull(swap.Problem);
        Assert.Null(swap.CameOut);
        Assert.Equal("old", await File.ReadAllTextAsync(Path.Combine(outside, "Todo.md"), TestContext.Current.CancellationToken));
        Assert.Equal("Todo.md", Path.GetFileName(Assert.Single(Directory.EnumerateFileSystemEntries(outside))));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_tmp_file_already_there_is_a_problem_and_the_note_is_untouched()
    {
        await File.WriteAllTextAsync(_note, "old", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_vault, ".Todo.md.sindri-tmp"), "left", TestContext.Current.CancellationToken);

        var swap = _files.Swap(_note, "new", _vault);

        Assert.Equal((null, "a tmp file is already there", "old", "left"), (swap.CameOut, swap.Problem, await File.ReadAllTextAsync(_note, TestContext.Current.CancellationToken), await File.ReadAllTextAsync(Path.Combine(_vault, ".Todo.md.sindri-tmp"), TestContext.Current.CancellationToken)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Leftover_finds_the_tmp_file_and_delete_removes_it()
    {
        Assert.Null(_files.Leftover(_note));
        var tmp = Path.Combine(_vault, ".Todo.md.sindri-tmp");
        await File.WriteAllTextAsync(tmp, "left", TestContext.Current.CancellationToken);

        Assert.Equal(tmp, _files.Leftover(_note));
        _files.Delete(tmp);
        _files.Delete(tmp);   // a missing file is fine

        Assert.Null(_files.Leftover(_note));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Keep_renames_the_file_with_the_utc_time_in_its_name()
    {
        var tmp = Path.Combine(_vault, ".Todo.md.sindri-tmp");
        await File.WriteAllTextAsync(tmp, "kept", TestContext.Current.CancellationToken);

        var kept = _files.Keep(tmp, new DateTimeOffset(2026, 11, 8, 14, 30, 5, TimeSpan.FromHours(2)));

        Assert.Equal(Path.Combine(_vault, ".Todo.md.sindri-tmp.keep-20261108T123005Z"), kept);
        Assert.Equal(("kept", false), (await File.ReadAllTextAsync(kept, TestContext.Current.CancellationToken), File.Exists(tmp)));
    }

    [Fact, Trait("Lane", "integration")]
    public void The_intent_round_trips_and_clears()
    {
        Assert.Null(_files.ReadIntent());

        _files.WriteIntent("aaa");
        _files.WriteIntent("bbb");
        Assert.Equal("bbb", _files.ReadIntent());

        _files.ClearIntent();
        Assert.Null(_files.ReadIntent());
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(TodoFolder));
        }
    }

    [Fact, Trait("Lane", "integration")]
    public void A_base_round_trips_and_is_named_by_its_hash_with_mode_0600()
    {
        var hash = _files.SaveBase(new NoteBase(["- [ ] one", "- [x] two"]));

        Assert.Equal(Sha(Encoding.UTF8.GetBytes("- [ ] one\n- [x] two\n")), hash);
        Assert.Equal(["- [ ] one", "- [x] two"], _files.LoadBase(hash)!.Lines);
        var path = Path.Combine(TodoFolder, "note-base-" + hash + ".md");
        Assert.True(File.Exists(path));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_tampered_or_missing_base_loads_as_null()
    {
        var hash = _files.SaveBase(new NoteBase(["- [ ] one"]));
        Assert.Null(_files.LoadBase(new string('0', 64)));

        await File.WriteAllTextAsync(Path.Combine(TodoFolder, "note-base-" + hash + ".md"), "- [ ] tampered\n", TestContext.Current.CancellationToken);

        Assert.Null(_files.LoadBase(hash));
    }

    [Fact, Trait("Lane", "integration")]
    public void Deleting_bases_keeps_only_the_named_one_or_none()
    {
        var one = _files.SaveBase(new NoteBase(["- [ ] one"]));
        var two = _files.SaveBase(new NoteBase(["- [ ] two"]));

        _files.DeleteBases(two);
        Assert.Equal((null, true), (_files.LoadBase(one), _files.LoadBase(two) is not null));

        _files.DeleteBases(keep: null);
        Assert.Null(_files.LoadBase(two));
    }

    private static int Link(string existing, string link)
    {
        var info = new System.Diagnostics.ProcessStartInfo("/bin/ln") { UseShellExecute = false, RedirectStandardError = true };
        info.ArgumentList.Add(existing);
        info.ArgumentList.Add(link);
        using var run = System.Diagnostics.Process.Start(info)!;
        run.WaitForExit();
        return run.ExitCode;
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Reading_an_unchanged_note_again_spawns_no_stat_and_a_changed_one_does()
    {
        await File.WriteAllTextAsync(_note, "- [ ] one\n", TestContext.Current.CancellationToken);
        var processes = new FakeProcesses().When(static (program, _) => program == "/usr/bin/stat", FakeProcesses.Ok("1\n"));
        var files = new FileTodoNoteFiles(new FakeSindriHome(Path.Combine(_root, "home")), TimeProvider.System, new NoteLinkCounter(processes));

        _ = files.Read(_note);
        _ = files.Read(_note);
        var unchanged = processes.Calls.Count;
        await File.WriteAllTextAsync(_note, "- [ ] one\n- [ ] two\n", TestContext.Current.CancellationToken);
        _ = files.Read(_note);

        Assert.Equal((1, 2), (unchanged, processes.Calls.Count));
    }
}
