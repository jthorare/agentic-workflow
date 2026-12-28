using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.Views.Terminal;

/// <summary>
/// The files and pictures of a paste or a drop (issue 6083), for every view that holds a terminal. Copied or dropped files win over the text beside them, so a
/// file goes as bytes and never as its path; a picture goes only when there is no text, so a text paste stays as it was.
/// </summary>
internal static class TerminalFiles
{
    /// <summary>Gives the agent the clipboard's files or picture.</summary>
    /// <param name="view">The terminal that takes them.</param>
    /// <param name="clipboard">The window's clipboard, or null.</param>
    /// <returns>True when the clipboard held some; false leaves the paste to the caller.</returns>
    internal static async Task<bool> TryAttach(TerminalViewViewModel view, IClipboard? clipboard)
    {
        var files = await OnClipboard(clipboard).ConfigureAwait(true);
        if (files.Count == 0)
        {
            return false;
        }

        await view.Attach(files, CancellationToken.None).ConfigureAwait(true);
        return true;
    }

    /// <summary>The clipboard's files, else its picture when it holds no text; empty when there is neither or it can't be read.</summary>
    /// <param name="clipboard">The clipboard, or null.</param>
    /// <returns>The files.</returns>
    internal static async Task<IReadOnlyList<TerminalFile>> OnClipboard(IClipboard? clipboard)
    {
        if (clipboard is null)
        {
            return [];
        }

        try
        {
            var files = await Of(await clipboard.TryGetFilesAsync().ConfigureAwait(true)).ConfigureAwait(true);
            if (files.Count > 0 || !string.IsNullOrEmpty(await clipboard.TryGetTextAsync().ConfigureAwait(true)))
            {
                return files;
            }

            return await clipboard.TryGetBitmapAsync().ConfigureAwait(true) is { } bitmap ? [Picture(bitmap)] : [];
        }
        catch (Exception ex) when (ex is TimeoutException or System.Runtime.InteropServices.ExternalException or IOException or InvalidOperationException or ObjectDisposedException or OperationCanceledException or NotSupportedException or ArgumentException)
        {
            return [];   // the clipboard is locked or holds something unreadable: the paste goes on as text
        }
    }

    /// <summary>The files or the picture of a drop; empty when it holds neither.</summary>
    /// <param name="data">What was dropped.</param>
    /// <returns>The files.</returns>
    internal static async Task<IReadOnlyList<TerminalFile>> Dropped(IDataTransfer data)
    {
        var files = await Of(data.TryGetFiles()).ConfigureAwait(true);
        return files.Count > 0 ? files : data.TryGetBitmap() is { } bitmap ? [Picture(bitmap)] : [];
    }

    // A folder is left out: an agent takes a file.
    private static async Task<IReadOnlyList<TerminalFile>> Of(IEnumerable<IStorageItem>? items)
    {
        List<TerminalFile> files = [];
        foreach (var file in (items ?? []).OfType<IStorageFile>())
        {
            var size = (await file.GetBasicPropertiesAsync().ConfigureAwait(true)).Size ?? 0;
            files.Add(new TerminalFile(file.Name, (long)size, cancellationToken => Read(file, cancellationToken)));
        }

        return files;
    }

    private static async Task<byte[]> Read(IStorageFile file, CancellationToken cancellationToken)
    {
        var stream = await file.OpenReadAsync().ConfigureAwait(true);
        await using (stream.ConfigureAwait(true))
        {
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy, cancellationToken).ConfigureAwait(true);
            return copy.ToArray();
        }
    }

    // why: encoding a large picture takes long enough to hold the UI, so it happens on the read, after the line says the file is going out
    private static TerminalFile Picture(Bitmap bitmap) => new("picture.png", 0, cancellationToken => Task.Run(
        () =>
        {
            using var png = new MemoryStream();
            bitmap.Save(png, PngBitmapEncoderOptions.Default);
            return png.ToArray();
        },
        cancellationToken));
}
