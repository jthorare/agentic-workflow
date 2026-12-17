using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Health;

namespace Aw.Sindri.Infrastructure.Health;

/// <summary>The drafts as files in one folder ('$AW_STATE_DIR/self-heal/drafts/'), the folder 0700 and each draft 0600.</summary>
/// <param name="folder">The drafts folder.</param>
internal sealed class FileSelfHealDrafts(string folder) : ISelfHealDrafts
{
    public async ValueTask<Result<SelfHealDraftSaved>> Save(string name, string body, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(body);
        var path = Path.Combine(folder, name);
        try
        {
            OwnerOnly.EnsureDirectory(folder);
            if (File.Exists(path))
            {
                return new SelfHealDraftSaved(path, Created: false);
            }

            var temp = path + ".tmp-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
            await File.WriteAllTextAsync(temp, body, cancellationToken).ConfigureAwait(false);
            OwnerOnly.RestrictFiles(temp);
            return Move(temp, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.SelfHealDraftUnwritable.With($"can't write {path}: {e.Message}");
        }
    }

    public ValueTask<SelfHealDraftsStatus> Status(CancellationToken cancellationToken)
    {
        try
        {
            var count = 0;
            DateTimeOffset? newest = null;
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!SelfHealDraft.IsName(file.Name))
                {
                    continue;
                }

                count++;
                var written = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero);
                newest = newest is { } seen && seen >= written ? seen : written;
            }

            return ValueTask.FromResult(new SelfHealDraftsStatus(count, newest, folder));
        }
        catch (DirectoryNotFoundException)
        {
            return ValueTask.FromResult(new SelfHealDraftsStatus(0, NewestAt: null, folder));   // no run has written a draft yet
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return ValueTask.FromResult(new SelfHealDraftsStatus(0, NewestAt: null, folder, Unreadable: true));
        }
    }

    // why: a second writer of the same failure may land first; its draft holds the same text, so ours is dropped.
    private static SelfHealDraftSaved Move(string temp, string path)
    {
        try
        {
            File.Move(temp, path, overwrite: false);
            return new SelfHealDraftSaved(path, Created: true);
        }
        catch (IOException) when (File.Exists(path))
        {
            File.Delete(temp);
            return new SelfHealDraftSaved(path, Created: false);
        }
    }
}
