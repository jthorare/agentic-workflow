using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>
/// The hosts folder: '&lt;home&gt;/remote/hosts/&lt;host&gt;/' (0700) holds 'host.json', 'device.token' (0600), 'control.json' while the tunnel is up, and
/// 'keeper.lock'. The lock is an exclusive open of that file: the OS drops it when the keeper's process ends, however it ends.
/// </summary>
internal sealed class FileRemoteHostStore(TunnelSettings settings) : IRemoteHostStore
{
    internal const string EntryFile = "host.json";
    internal const string TokenFile = "device.token";
    internal const string ControlFile = "control.json";
    internal const string LockFile = "keeper.lock";

    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(TunnelJsonContext.Default, indented: true);

    /// <inheritdoc />
    public Result<IReadOnlyList<RemoteHostEntry>> List() => Guarded<IReadOnlyList<RemoteHostEntry>>(() =>
    {
        if (!Directory.Exists(settings.HostsDirectory))
        {
            return [];
        }

        return [.. Directory.EnumerateDirectories(settings.HostsDirectory).Order(StringComparer.Ordinal).Select(static d => ReadEntry(Path.Combine(d, EntryFile))).OfType<RemoteHostEntry>()];
    });

    /// <inheritdoc />
    public Result<RemoteHostEntry?> Find(SshHost host) => Guarded(() => ReadEntry(Path.Combine(Folder(host), EntryFile)));

    /// <inheritdoc />
    public Result<IDisposable?> Hold(SshHost host) => Guarded<IDisposable?>(() =>
    {
        Ensure(host);
        try
        {
            return new FileStream(Path.Combine(Folder(host), LockFile), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException) when (File.Exists(Path.Combine(Folder(host), LockFile)))
        {
            return null;   // another process has it open
        }
    });

    /// <inheritdoc />
    public Result<Unit> Save(RemoteHostEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var host = SshHost.Parse(entry.Host);
        return host.IsError ? host.Error : Guarded(() =>
        {
            Ensure(host.Value);
            OwnerOnly.WriteAtomically(Path.Combine(Folder(host.Value), EntryFile), AwJson.Serialize(entry, _json));
            return Unit.Value;
        });
    }

    /// <inheritdoc />
    public Result<DeviceToken?> Token(SshHost host) => Guarded(() =>
    {
        var path = Path.Combine(Folder(host), TokenFile);
        var text = File.Exists(path) ? File.ReadAllText(path).Trim() : string.Empty;
        return text.Length == 0 ? null : new DeviceToken(text);
    });

    /// <inheritdoc />
    public Result<Unit> SaveToken(SshHost host, DeviceToken? token)
    {
        return Guarded(() =>
        {
            Ensure(host);
            if (token is null)
            {
                File.Delete(Path.Combine(Folder(host), TokenFile));   // no error when it is missing
                return Unit.Value;
            }

            OwnerOnly.WriteAtomically(Path.Combine(Folder(host), TokenFile), Encoding.UTF8.GetBytes(token.Value + "\n"));
            return Unit.Value;
        });
    }

    /// <inheritdoc />
    public Result<Unit> Publish(SshHost host, ControlEndpoint? endpoint) => Guarded(() =>
    {
        var path = Path.Combine(Folder(host), ControlFile);
        if (endpoint is null)
        {
            if (File.Exists(path))   // a delete in a folder that isn't there throws
            {
                File.Delete(path);
            }
        }
        else
        {
            Ensure(host);
            OwnerOnly.WriteAtomically(path, AwJson.Serialize(endpoint, _json));
        }

        return Unit.Value;
    });

    /// <inheritdoc />
    public Result<Unit> Forget(SshHost host) => Guarded(() =>
    {
        var folder = Folder(host);
        if (!Directory.Exists(folder))
        {
            return Unit.Value;
        }

        // why: the caller holds keeper.lock, and that file is never deleted. A connect that opened it a moment ago would lock the deleted file while the
        // next one makes and locks a new file: two keepers for one host. An empty folder with the lock file is harmless, and List skips it.
        foreach (var file in Directory.EnumerateFiles(folder).Where(static f => !string.Equals(Path.GetFileName(f), LockFile, StringComparison.Ordinal)))
        {
            File.Delete(file);
        }

        return Unit.Value;
    });

    private string Folder(SshHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        return Path.Combine(settings.HostsDirectory, host.Value);
    }

    private void Ensure(SshHost host)
    {
        OwnerOnly.EnsureDirectory(Path.GetDirectoryName(settings.HostsDirectory) ?? settings.HostsDirectory);
        OwnerOnly.EnsureDirectory(settings.HostsDirectory);
        OwnerOnly.EnsureDirectory(Folder(host));
    }

    // A damaged or missing entry reads as none: the host shows up again the next time it is connected.
    private static RemoteHostEntry? ReadEntry(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        var entry = AwJson.Deserialize<RemoteHostEntry>(File.ReadAllBytes(path), _json);
        return entry.IsError ? null : entry.Value;
    }

    private Result<T> Guarded<T>(Func<T> work)
    {
        try
        {
            return Results.Success(work());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.HostStoreUnavailable.With($"{settings.HostsDirectory} can't be read or written: {e.Message} (fix: check its permissions)");
        }
    }
}
