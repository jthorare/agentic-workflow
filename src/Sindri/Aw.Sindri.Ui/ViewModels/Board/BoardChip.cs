namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One chip on a board card or in the metrics strip: its words, an optional icon and its colour family.</summary>
/// <param name="Text">The words.</param>
/// <param name="Tone">The colour family.</param>
/// <param name="Glyph">The icon beside the words; <see cref="StateGlyph.None"/> for none.</param>
internal sealed record BoardChip(string Text, BoardTone Tone, StateGlyph Glyph = StateGlyph.None)
{
    /// <summary>True for a green chip.</summary>
    public bool IsOk => Tone == BoardTone.Ok;

    /// <summary>True for an amber chip.</summary>
    public bool IsWaiting => Tone == BoardTone.Waiting;

    /// <summary>True for a red chip.</summary>
    public bool IsError => Tone == BoardTone.Error;

    /// <summary>True for a blue chip.</summary>
    public bool IsRunning => Tone == BoardTone.Running;

    /// <summary>True when the chip has an icon.</summary>
    public bool HasGlyph => Glyph != StateGlyph.None;
}
