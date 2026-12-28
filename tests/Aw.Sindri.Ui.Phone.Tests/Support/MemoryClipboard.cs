using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>The clipboard in memory.</summary>
internal sealed class MemoryClipboard : IClipboard
{
    internal string? Text { get; private set; }

    internal bool Refuse { get; set; }

    public Task<bool> SetText(string text, CancellationToken cancellationToken)
    {
        Text = Refuse ? Text : text;
        return Task.FromResult(!Refuse);
    }
}
