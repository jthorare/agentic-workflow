using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Aw.Sindri.Ui.Views.Controls;

/// <summary>
/// The shaped text runs of the last paint (#5742). Shaping is the costly part of a paint, and from one frame to the next most rows stay as they were, so a run that was
/// on screen in the last paint is drawn again as it is, also when it moved to another row. A run that a paint did not use is let go.
/// </summary>
internal sealed class TerminalTextCache
{
    private readonly Dictionary<Run, Shaped> _runs = [];
    private readonly Typeface[] _faces = new Typeface[4];
    private FontFamily? _family;
    private double _fontSize;
    private int _paint;

    /// <summary>Gets how many runs this cache has shaped.</summary>
    internal int Created { get; private set; }

    /// <summary>Starts a paint: another font or size lets every run go.</summary>
    /// <param name="family">The mono font.</param>
    /// <param name="fontSize">The font size in px.</param>
    internal void Begin(FontFamily family, double fontSize)
    {
        if (!family.Equals(_family) || !fontSize.Equals(_fontSize))
        {
            Clear();
            (_family, _fontSize) = (family, fontSize);
            for (var i = 0; i < _faces.Length; i++)
            {
                _faces[i] = new Typeface(family, (i & 2) != 0 ? FontStyle.Italic : FontStyle.Normal, (i & 1) != 0 ? FontWeight.Bold : FontWeight.Normal);
            }
        }

        _paint++;
    }

    /// <summary>The shaped run, made on first use.</summary>
    /// <param name="text">The characters.</param>
    /// <param name="bold">Bold.</param>
    /// <param name="italic">Italic.</param>
    /// <param name="underline">Underlined.</param>
    /// <param name="brush">The text colour.</param>
    /// <returns>The run, owned by the cache.</returns>
    internal TextLayout Get(string text, bool bold, bool italic, bool underline, IBrush brush)
    {
        var face = (italic ? 2 : 0) + (bold ? 1 : 0);
        var key = new Run(text, face, underline, brush);
        if (!_runs.TryGetValue(key, out var shaped))
        {
#pragma warning disable CA2000 // the cache owns the layout: End and Clear dispose it
            shaped = new Shaped(new TextLayout(text, _faces[face], _fontSize, brush, textDecorations: underline ? TextDecorations.Underline : null));
#pragma warning restore CA2000
            _runs[key] = shaped;
            Created++;
        }

        shaped.Paint = _paint;
        return shaped.Layout;
    }

    /// <summary>Ends a paint: the runs it did not use are let go, so the cache never holds more than one screen.</summary>
    internal void End()
    {
        foreach (var (key, shaped) in _runs)
        {
            if (shaped.Paint != _paint)
            {
                shaped.Layout.Dispose();
                _ = _runs.Remove(key);
            }
        }
    }

    /// <summary>Lets every run go.</summary>
    internal void Clear()
    {
        foreach (var shaped in _runs.Values)
        {
            shaped.Layout.Dispose();
        }

        _runs.Clear();
    }

    private sealed record Run(string Text, int Face, bool Underline, IBrush Brush);

    private sealed class Shaped(TextLayout layout)
    {
        public TextLayout Layout { get; } = layout;

        public int Paint { get; set; }
    }
}
