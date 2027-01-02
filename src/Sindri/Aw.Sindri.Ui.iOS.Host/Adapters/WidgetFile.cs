using System.Runtime.InteropServices;
using Aw.Kernel;
using Aw.Sindri.Ui.Phone.Widgets;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>
/// The file the widgets read, in the folder the app shares with them. It holds titles and counts and no credential. iOS opens it after the first unlock, so that
/// a widget can be drawn while the phone is locked, and it stays out of backups.
/// </summary>
internal sealed partial class WidgetFile : IWidgetSnapshotStorage
{
    private static readonly ErrorDefinition _failed = new("AW-WIDGET-005", ErrorKind.Unavailable, "The widgets' file could not be used.");

    /// <summary>The App Group of the app and its widget.</summary>
    internal static string Group { get; } = "group." + NSBundle.MainBundle.BundleIdentifier;

    // Null in a build that was signed without the App Group: the app then works without widgets.
    private static string? Path
    {
        get
        {
            using var folder = NSFileManager.DefaultManager.GetContainerUrl(Group);
            return folder?.Path is { } path ? System.IO.Path.Combine(path, "widget-snapshot.json") : null;
        }
    }

    /// <summary>Asks iOS to draw the widgets again. Any thread.</summary>
    [LibraryImport("__Internal", EntryPoint = "sindri_widgets_reload")]
    internal static partial void Reload();

    /// <inheritdoc />
    public async Task<Result<byte[]?>> ReadBytesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Path is not { } path || !File.Exists(path))
        {
            return (byte[]?)null;
        }

        try
        {
            // One byte over the cap is enough for the codec to refuse it.
            var file = File.OpenRead(path);
            await using (file.ConfigureAwait(false))
            {
                var bytes = new byte[Math.Min(file.Length, WidgetSnapshot.MaxSnapshotBytes + 1)];
                var read = await file.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                return bytes[..read];
            }
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            return _failed.With(failed.GetType().Name);
        }
    }

    /// <inheritdoc />
    public Task<Result<Unit>> WriteBytesAsync(ReadOnlyMemory<byte> utf8Bytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Path is not { } path)
        {
            return Task.FromResult<Result<Unit>>(_failed.With("this build has no App Group"));
        }

        using var bytes = NSData.FromArray(utf8Bytes.ToArray());
        var saved = bytes.Save(path, NSDataWritingOptions.Atomic | NSDataWritingOptions.FileProtectionCompleteUntilFirstUserAuthentication, out var error);
        using var reason = error;
        if (!saved)
        {
            return Task.FromResult<Result<Unit>>(_failed.With(error?.LocalizedDescription ?? _failed.Title));
        }

        // Each atomic write is a new file, so it is marked every time.
        using var file = NSUrl.FromFilename(path);
        _ = file.SetResource(NSUrl.IsExcludedFromBackupKey, NSNumber.FromBoolean(value: true));
        return Task.FromResult<Result<Unit>>(Unit.Value);
    }

    /// <inheritdoc />
    public Task<Result<Unit>> DeleteAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (Path is { } path)
            {
                File.Delete(path);
            }

            return Task.FromResult<Result<Unit>>(Unit.Value);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            return Task.FromResult<Result<Unit>>(_failed.With(failed.GetType().Name));
        }
    }
}
