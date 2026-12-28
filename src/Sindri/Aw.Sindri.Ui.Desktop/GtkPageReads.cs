using System.Runtime.InteropServices;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// Reads a WebKitWebView (issue 7048): the answer of a script and WebKit's own picture. Both are asked on GTK's thread and answered there later, and nothing waits for that thread.
/// The script runs in a world of its own: it sees the page's document, but none of the page's scripts can see it or change what it calls.
/// </summary>
/// <param name="page">The WebKitWebView.</param>
internal sealed class GtkPageReads(nint page)
{
    private const string World = "sindri-marks";
    private const int VisiblePart = 0;   // WebKitSnapshotRegion: what the person sees
    private const int Argb = 0;          // cairo's 32 bits with all four bytes in use
    private const int PixelBytes = 4;

    // GTK keeps the addresses of these, so they are never collected.
    private static readonly WebKitGtk.Ready _answered = static (source, result, data) => Take(data, Answer(WebKitGtk.Evaluated(source, result, 0)));
    private static readonly WebKitGtk.Ready _snapped = static (source, result, data) => Take(data, WebKitGtk.Snapped(source, result, 0));
    private static readonly WebKitGtk.Written _written = static (data, bytes, length) => Write(data, bytes, length);

    /// <summary>Runs a script and gives its text.</summary>
    /// <param name="script">One expression.</param>
    /// <returns>The text; null when the script gave none, or the page is gone.</returns>
    internal Task<string?> Run(string script) => Ask<string?>(data => WebKitGtk.Evaluate(page, script, -1, World, 0, 0, _answered, data));

    /// <summary>Takes WebKit's picture of what shows.</summary>
    /// <returns>The picture; null when WebKit gives none.</returns>
    internal async Task<PagePicture?> Picture()
    {
        var picture = await Ask<nint>(data => WebKitGtk.Snapshot(page, VisiblePart, 0, 0, _snapped, data)).ConfigureAwait(false);
        if (picture == 0)
        {
            return null;
        }

        try
        {
            return Read(picture);   // on no particular thread: writing the file would hold up the page
        }
        finally
        {
            WebKitGtk.ReleasePicture(picture);
        }
    }

    // The question holds its own answer until GTK calls back. WebKit answers with nothing when the page closes first.
    private static async Task<T> Ask<T>(Action<nint> ask)
    {
        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        await GtkThread.Run(() =>
        {
            var held = GCHandle.Alloc(answer);
            try
            {
                ask(GCHandle.ToIntPtr(held));
            }
            catch
            {
                held.Free();   // an older WebKitGTK without this call
                throw;
            }
        }).ConfigureAwait(false);
        return await answer.Task.ConfigureAwait(false);
    }

    private static void Take<T>(nint data, T answer)
    {
        var held = GCHandle.FromIntPtr(data);
        (held.Target as TaskCompletionSource<T>)?.SetResult(answer);
        held.Free();
    }

    private static string? Answer(nint value)
    {
        if (value == 0)
        {
            return null;
        }

        var text = WebKitGtk.IsText(value) != 0 ? WebKitGtk.Text(value) : 0;
        var answer = Marshal.PtrToStringUTF8(text);
        WebKitGtk.Free(text);
        WebKitGtk.Release(value);
        return answer;
    }

    private static PagePicture? Read(nint picture)
    {
        var (line, height, stride) = (WebKitGtk.Width(picture) * PixelBytes, WebKitGtk.Height(picture), WebKitGtk.Stride(picture));
        var from = WebKitGtk.Pixels(picture);
        if (from == 0 || line <= 0 || height <= 0 || WebKitGtk.Format(picture) != Argb)
        {
            return null;
        }

        var pixels = new byte[line * height];
        for (var y = 0; y < height; y++)
        {
            Marshal.Copy(from + ((nint)y * stride), pixels, y * line, line);
        }

        return Png(picture) is { } png ? new PagePicture(png, pixels) : null;
    }

    private static byte[]? Png(nint picture)
    {
        using var file = new MemoryStream();
        var held = GCHandle.Alloc(file);
        try
        {
            return WebKitGtk.WritePng(picture, _written, GCHandle.ToIntPtr(held)) == 0 ? file.ToArray() : null;
        }
        finally
        {
            held.Free();
        }
    }

    private static int Write(nint data, nint bytes, uint length)
    {
        var part = new byte[length];
        Marshal.Copy(bytes, part, 0, part.Length);
        (GCHandle.FromIntPtr(data).Target as MemoryStream)?.Write(part);
        return 0;
    }
}
