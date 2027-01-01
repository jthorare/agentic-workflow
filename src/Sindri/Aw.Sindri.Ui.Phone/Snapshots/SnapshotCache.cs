using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Snapshots;

/// <summary>
/// The last thing each tab showed of each saved computer, one encrypted file each, so that the app has something to draw before the computer answers.
/// A file is a picture of an earlier time: nothing may be changed from it. Without protected files it keeps nothing.
/// A wipe waits for a write under way, and no read that began before it brings anything back.
/// </summary>
/// <param name="files">The phone's protected files, or null.</param>
internal sealed class SnapshotCache(IProtectedFiles? files)
{
    /// <summary>The biggest file that is kept. A bigger one would take too long to draw from, and the fresh read does without.</summary>
    internal const int MaxBytes = 2 * 1024 * 1024;

    /// <summary>How far apart the writes of one file are at least. A busy board is read each second.</summary>
    internal static readonly TimeSpan Apart = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(SnapshotJsonContext.Default);

    private readonly Lock _gate = new();      // what is kept, and the disk
    private readonly Lock _writing = new();   // one write at a time, so an older one never ends last
    private readonly Dictionary<string, Func<byte[]>> _waiting = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _written = new(StringComparer.Ordinal);
    private readonly HashSet<string> _undeleted = new(StringComparer.Ordinal);   // a wiped file that the disk didn't let go counts as gone
    private int _turn;

    /// <summary>Gets or sets who is told that a computer's snapshots went, or everyone's with null. Told on the wiping thread.</summary>
    internal Action<string?>? Wiped { get; set; }

    /// <summary>Gets a number that each wipe changes. A read takes it as it starts and hands it to <see cref="Keep"/>.</summary>
    internal int Turn
    {
        get
        {
            lock (_gate)
            {
                return _turn;
            }
        }
    }

    /// <summary>Tells whether something is kept, without reading it.</summary>
    /// <typeparam name="T">Which snapshot.</typeparam>
    /// <param name="computer">The computer's id.</param>
    /// <returns>True when there is a file.</returns>
    internal bool Has<T>(string computer)
        where T : class, ISnapshot
    {
        if (PathOf<T>(computer) is not { } path)
        {
            return false;
        }

        lock (_gate)
        {
            return !_undeleted.Contains(path) && File.Exists(path);
        }
    }

    /// <summary>Reads what was kept.</summary>
    /// <typeparam name="T">Which snapshot.</typeparam>
    /// <param name="computer">The computer's id.</param>
    /// <returns>It, or null when there is none that can be read.</returns>
    internal T? Read<T>(string computer)
        where T : class, ISnapshot
    {
        if (PathOf<T>(computer) is not { } path)
        {
            return null;
        }

        byte[] bytes;
        lock (_gate)
        {
            if (_undeleted.Contains(path) || !File.Exists(path))
            {
                return null;
            }

            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
            {
                // why: a locked phone gives nothing, and the tab then loads as it did without a snapshot
                return null;
            }
        }

        return AwJson.Deserialize<T>(bytes, _json).Match(static kept => (T?)kept, static _ => null);
    }

    /// <summary>Keeps what a read gave, off the caller's thread. One that comes soon after the last waits for a later one or for <see cref="Flush"/>.</summary>
    /// <typeparam name="T">Which snapshot.</typeparam>
    /// <param name="computer">The computer's id.</param>
    /// <param name="value">The snapshot.</param>
    /// <param name="turn">The <see cref="Turn"/> from before the read.</param>
    /// <returns>Ends when it is on the disk, or waits.</returns>
    internal Task Keep<T>(string computer, T value, int turn)
        where T : class, ISnapshot
    {
        if (PathOf<T>(computer) is not { } path)
        {
            return Task.CompletedTask;
        }

        lock (_gate)
        {
            if (turn != _turn)
            {
                return Task.CompletedTask;
            }

            _waiting[path] = () => AwJson.Serialize(value, _json);
            if (_written.TryGetValue(path, out var last) && value.At >= last && value.At - last < Apart)
            {
                return Task.CompletedTask;
            }

            _written[path] = value.At;
        }

        return Task.Run(() => Write(path));
    }

    /// <summary>Writes what still waits, as the app leaves the screen.</summary>
    /// <returns>Ends when nothing waits.</returns>
    internal Task Flush()
    {
        string[] waiting;
        lock (_gate)
        {
            waiting = [.. _waiting.Keys];
        }

        return waiting.Length == 0 ? Task.CompletedTask : Task.Run(() => Array.ForEach(waiting, Write));
    }

    /// <summary>Deletes what is kept of one computer, now.</summary>
    /// <param name="computer">The computer's id.</param>
    internal void Wipe(string computer)
    {
        var prefix = Prefix(computer);
        Drop(name => name.StartsWith(prefix, StringComparison.Ordinal));
        Wiped?.Invoke(computer);
    }

    /// <summary>Deletes everything that is kept, now.</summary>
    internal void WipeAll()
    {
        Drop(static _ => true);
        Wiped?.Invoke(null);
    }

    /// <summary>Deletes what is left of computers that aren't saved any more.</summary>
    /// <param name="computers">The ids of the saved ones.</param>
    internal void KeepOnly(IEnumerable<string> computers)
    {
        string[] saved = [.. computers.Select(Prefix)];
        Drop(name => !Array.Exists(saved, s => name.StartsWith(s, StringComparison.Ordinal)));
    }

    // why: a file's name isn't encrypted, so it doesn't say which computer it is of
    private static string Prefix(string computer) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(computer))) + ".";

    private string? PathOf<T>(string computer) => files is null ? null : Path.Combine(files.Folder, Prefix(computer) + typeof(T).Name + ".json");

    private void Write(string path)
    {
        lock (_writing)
        {
            Func<byte[]>? make;
            int turn;
            lock (_gate)
            {
                if (!_waiting.Remove(path, out make))
                {
                    return;
                }

                turn = _turn;
            }

            var bytes = make();   // why: outside the gate, so that a big board holds up no wipe and no screen
            lock (_gate)
            {
                if (turn == _turn)
                {
                    Put(path, bytes);
                }
            }
        }
    }

    private void Put(string path, byte[] bytes)
    {
        if (bytes.Length > MaxBytes)
        {
            Delete(path);   // why: the older one would show a board that is gone by now
            return;
        }

        try
        {
            _ = Directory.CreateDirectory(files!.Folder);   // why: only a cache with files has a path to write
            files.KeepOutOfBackups(files.Folder);           // before the file: it is never in a folder that a backup takes
            files.WriteEncrypted(path, bytes);
            _ = _undeleted.Remove(path);
            files.KeepOutOfBackups(path);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            // why: a full disk or a phone that locked meanwhile costs only the early drawing. The next read writes again.
            _ = _written.Remove(path);
        }
    }

    private void Drop(Func<string, bool> mine)
    {
        lock (_gate)
        {
            _turn++;
            foreach (var path in _waiting.Keys.Where(p => mine(Path.GetFileName(p))).ToList())
            {
                _ = _waiting.Remove(path);
            }

            foreach (var path in Found().Where(p => mine(Path.GetFileName(p))))
            {
                Delete(path);
            }
        }
    }

    private string[] Found()
    {
        try
        {
            return files is not null && Directory.Exists(files.Folder) ? Directory.GetFiles(files.Folder) : [];
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            return [.. _written.Keys];
        }
    }

    private void Delete(string path)
    {
        _ = _written.Remove(path);
        try
        {
            File.Delete(path);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            _ = _undeleted.Add(path);
        }
    }
}
