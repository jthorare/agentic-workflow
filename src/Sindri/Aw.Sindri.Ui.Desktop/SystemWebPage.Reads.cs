using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// The page as marking a fault reads it (<see cref="SystemWebPage"/>, continued; issue 7048). On Linux through <see cref="GtkPageReads"/>, on macOS pictures go through <see cref="MacPageReads"/>.
/// Elsewhere the script goes through the view, and there is no picture yet.
/// </summary>
internal sealed partial class SystemWebPage
{
    private GtkPageReads? _reads;
    private MacPageReads? _macReads;

    /// <inheritdoc />
    public async Task<string?> Run(string script, CancellationToken cancellationToken)
    {
        if (!IsReady)
        {
            return null;
        }

        try
        {
            return OperatingSystem.IsLinux()
                ? await (_reads?.Run(script) ?? Task.FromResult<string?>(null)).ConfigureAwait(true)
                : await _view.InvokeScript(script).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // why: whatever the system's engine throws, the page only didn't answer
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<PagePicture?> Picture(PartBox marked, CancellationToken cancellationToken)
    {
        if (!IsReady)
        {
            return null;
        }

        try
        {
            if (_reads is { } reads)
            {
                return await reads.Picture(marked).ConfigureAwait(true);
            }

            if (OperatingSystem.IsMacOS() && _macReads is { } macReads)
            {
                return await macReads.Picture(marked, cancellationToken).ConfigureAwait(true);
            }

            return null;
        }
#pragma warning disable CA1031 // why: a picture that can't be taken is no picture, and the fault goes without one
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }
}
