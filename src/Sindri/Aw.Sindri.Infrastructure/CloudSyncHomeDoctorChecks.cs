using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Infrastructure;

/// <summary>
/// Doctor's check that Sindri's home is not inside a cloud-sync or backup folder (messages spec §8.1, retention): messages.db holds DM text,
/// and a sync client would copy it off the box. Folders match by whole path segment, on the home with its links resolved by RealPath.
/// A home outside every such folder is no row.
/// </summary>
/// <param name="settings">Names the home.</param>
internal sealed class CloudSyncHomeDoctorChecks(SindriSettings settings) : IDoctorChecks
{
    private const string Icloud = "iCloud Drive";
    private const string Dropbox = "Dropbox";
    private const string OneDrive = "OneDrive";
    private const string GoogleDrive = "Google Drive";

    public ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        var path = RealPath.Of(settings.Home) ?? Path.GetFullPath(settings.Home);
        var kind = KindOf(path.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries));
        IReadOnlyList<DoctorCheck> rows = kind is null
            ? []
            : [new DoctorCheck("home:cloud-sync", CheckState.Warn,
                $"{settings.Home} is inside a {kind} folder, so its sync client can copy messages.db (it holds DM text) off this box",
                "move it out of the synced folder and set AW_SINDRI_HOME to the new place (or exclude it in the sync client)")];
        return ValueTask.FromResult(rows);
    }

    private static string? KindOf(string[] segments)
    {
        for (var i = 0; i < segments.Length; i++)
        {
            var kind = SegmentKind(segments[i]) ?? (i > 0 && string.Equals(segments[i - 1], "CloudStorage", StringComparison.Ordinal) ? StorageKind(segments[i]) : null);
            if (kind is not null)
            {
                return kind;
            }
        }

        return null;
    }

    private static string? SegmentKind(string segment)
    {
        if (string.Equals(segment, "com~apple~CloudDocs", StringComparison.Ordinal) || string.Equals(segment, Icloud, StringComparison.Ordinal))
        {
            return Icloud;
        }

        if (string.Equals(segment, Dropbox, StringComparison.Ordinal))
        {
            return Dropbox;
        }

        if (string.Equals(segment, OneDrive, StringComparison.Ordinal) || segment.StartsWith(OneDrive + " - ", StringComparison.Ordinal))
        {
            return OneDrive;
        }

        return string.Equals(segment, GoogleDrive, StringComparison.Ordinal) ? GoogleDrive : null;
    }

    // macOS File Provider roots: ~/Library/CloudStorage/<Dropbox|OneDrive|GoogleDrive>-<account>.
    private static string? StorageKind(string segment) =>
        segment.StartsWith("Dropbox-", StringComparison.Ordinal) ? Dropbox
        : segment.StartsWith("OneDrive-", StringComparison.Ordinal) ? OneDrive
        : segment.StartsWith("GoogleDrive-", StringComparison.Ordinal) ? GoogleDrive
        : null;
}
