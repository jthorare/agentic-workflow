using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The in-memory clipboard: what was copied last, or a refusal when the test says so.</summary>
internal sealed class FakeClipboard : IClipboard
{
    /// <summary>The text copied last, or null.</summary>
    public string? Text { get; private set; }

    /// <summary>When true, every write is refused.</summary>
    public bool Refuse { get; set; }

    /// <summary>When supplied, delays the write until the test accepts or refuses it.</summary>
    internal TaskCompletionSource<bool>? WriteGate { get; set; }

    public async Task<bool> SetText(string text, CancellationToken cancellationToken)
    {
        if (Refuse || (WriteGate is { } gate && !await gate.Task.ConfigureAwait(false)))
        {
            return false;
        }

        Text = text;
        return true;
    }
}
