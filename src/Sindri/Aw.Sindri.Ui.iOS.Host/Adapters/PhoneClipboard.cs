using Aw.Sindri.Ui.Platform;
using UIKit;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>The iPhone's clipboard.</summary>
internal sealed class PhoneClipboard : IClipboard
{
    /// <inheritdoc />
    public Task<bool> SetText(string text, CancellationToken cancellationToken)
    {
        UIPasteboard.General.String = text;
        return Task.FromResult(true);
    }
}
