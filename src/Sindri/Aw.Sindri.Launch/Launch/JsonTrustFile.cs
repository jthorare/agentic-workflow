using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Safely edits a single JSON config file for an agent CLI's workspace trust list: takes an advisory lock beside the file,
/// re-reads right before writing (a running CLI rewrites the same file), writes a temp file in the same directory and renames it
/// over the original keeping its mode, and writes nothing when there is nothing to change. A file that doesn't parse is refused untouched.
/// </summary>
/// <param name="configPath">The JSON config file to edit.</param>
internal sealed class JsonTrustFile(string configPath)
{
    private const int Attempts = 5;

    private static readonly JsonSerializerOptions _write = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Runs after the file is read and before the re-read; a test uses it to play a running CLI that rewrites the file in between.</summary>
    internal Action? AfterRead { get; init; }

    /// <summary>How long a held lock is waited for.</summary>
    internal TimeSpan LockWait { get; init; } = TimeSpan.FromSeconds(5);

    internal static Error Refused(string why) =>
        SindriErrors.LaunchTrustUnavailable.With(why + " (fix: accept the trust prompt once by hand, or repair the file; Sindri never rewrites a file it can't parse)");

    internal static Result<Unit> ToUnit(Result<bool> result) => result.IsError ? result.Error : Results.Ok();

    internal static Result<TNode?> Child<TNode>(JsonObject parent, string name, Func<TNode>? make, string kind)
        where TNode : JsonNode
    {
        switch (parent[name])
        {
            case TNode existing:
                return existing;
            case null when !parent.ContainsKey(name):
                if (make is null)
                {
                    return (TNode?)null;
                }

                var made = make();
                parent[name] = made;
                return made;
            default:
                return Refused($"'{name}' in the file isn't {kind}");
        }
    }

    /// <summary>Applies <paramref name="mutate"/> under the advisory lock and returns <see langword="true"/> when the file was updated, <see langword="false"/> when no write was needed.</summary>
    internal async ValueTask<Result<bool>> Edit(string directory, bool createIfMissing, Func<JsonObject, string, Result<bool>> mutate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(directory);
        if (!Path.IsPathRooted(directory))
        {
            return KernelErrors.Invalid.With("A trusted directory is an absolute path");
        }

        var key = Path.GetFullPath(directory).TrimEnd('/');
        try
        {
            if (createIfMissing)
            {
                _ = Directory.CreateDirectory(Path.GetDirectoryName(configPath) ?? ".");
            }
            else if (!File.Exists(configPath))
            {
                return Results.Success(value: false);
            }

            var gate = await Lock(cancellationToken).ConfigureAwait(false);
            if (gate is null)
            {
                return Refused($"{configPath}.sindri.lock stayed held for {LockWait.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s");
            }

            await using (gate.ConfigureAwait(false))
            {
                return Apply(key, mutate);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Refused($"{configPath} couldn't be updated: {e.Message}");
        }
    }

    private Result<bool> Apply(string key, Func<JsonObject, string, Result<bool>> mutate)
    {
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var read = Read();
            var parsed = Parse(read);
            if (parsed.IsError)
            {
                return parsed.Error;
            }

            var root = parsed.Value;
            var changed = mutate(root, key);
            if (changed.IsError)
            {
                return changed.Error;
            }

            if (!changed.Value)
            {
                return Results.Success(value: false);   // already so: nothing is written
            }

            AfterRead?.Invoke();
            if (!Read().AsSpan().SequenceEqual(read))
            {
                continue;   // the file moved under us: apply to what it is now
            }

            Write(root, read);
            return Results.Success(value: true);
        }

        return Refused($"{configPath} kept changing while it was updated");
    }

    private static Result<JsonObject> Parse(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return new JsonObject();
        }

        try
        {
            return JsonNode.Parse(bytes) is JsonObject root ? root : Refused("the file's top level isn't a JSON object");
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            return Refused("the file isn't valid JSON: " + e.Message);
        }
    }

    private byte[] Read() => File.Exists(configPath) ? File.ReadAllBytes(configPath) : [];

    private void Write(JsonObject root, byte[] original)
    {
        var text = root.ToJsonString(_write);
        if (original.Length > 0 && original[^1] == (byte)'\n')
        {
            text += "\n";
        }

        var temp = string.Create(CultureInfo.InvariantCulture, $"{configPath}.sindri-tmp-{Environment.ProcessId}-{Guid.NewGuid():N}");
        var mode = ModeOf(configPath);
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var stream = new FileStream(temp, options))
            {
                stream.Write(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text));
                stream.Flush(flushToDisk: true);
            }

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(temp, mode);
            }

            File.Move(temp, configPath, overwrite: true);
        }
        catch
        {
            _ = OwnerOnly.TryDelete(temp);
            throw;
        }
    }

    /// <summary>The file's mode, kept across the rewrite; a new file is owner-only (it may hold user login or preference state).</summary>
    private static UnixFileMode ModeOf(string path) =>
        FileModes.TryRead(path) ?? (UnixFileMode.UserRead | UnixFileMode.UserWrite);

    private async ValueTask<FileStream?> Lock(CancellationToken cancellationToken)
    {
        var path = configPath + ".sindri.lock";
        var step = TimeSpan.FromMilliseconds(25);
        for (var waited = TimeSpan.Zero; ; waited += step)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (waited < LockWait)
            {
                await Task.Delay(step, cancellationToken).ConfigureAwait(false);
            }
            catch (IOException)
            {
                return null;
            }
        }
    }
}
