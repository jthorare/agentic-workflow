using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>
/// A text box with a <see cref="TextBox.MaxLength"/> that says in <see cref="CutNote"/> when a typed or pasted text lost its end, until the person
/// shortens the text or puts in one that fits whole. It leaves a sign of more than one UTF-16 unit out whole, which <see cref="TextBox.MaxLength"/> alone cuts apart.
/// </summary>
internal sealed class LimitedBox : TextBox
#pragma warning restore MA0182
{
    public static readonly DirectProperty<LimitedBox, string?> CutNoteProperty =
        AvaloniaProperty.RegisterDirect<LimitedBox, string?>(nameof(CutNote), static box => box.CutNote);

    private string? _cutNote;
    private int _cutAt;   // the text's length right after the last cut

    public LimitedBox() => PastingFromClipboard += OnPasting;

    /// <summary>Gets what to say under the box, or null.</summary>
    public string? CutNote
    {
        get => _cutNote;
        private set => SetAndRaise(CutNoteProperty, ref _cutNote, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBox);

    protected override void OnTextInput(TextInputEventArgs e)
    {
        if (!e.Handled && !IsReadOnly && e.Text is { } typed)
        {
            Put(typed);
            e.Handled = true;
        }

        base.OnTextInput(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty && (Text?.Length ?? 0) < _cutAt)
        {
            (CutNote, _cutAt) = (null, 0);
        }
    }

    // why: a paste does not pass OnTextInput, and no override can reach it
    private void OnPasting(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _ = PasteFrom(TopLevel.GetTopLevel(this)?.Clipboard);
    }

    private async Task PasteFrom(IClipboard? clipboard)
    {
        if (clipboard is null)
        {
            return;
        }

        var text = await clipboard.TryGetTextAsync().ConfigureAwait(true);
        if (!IsReadOnly && text is not null)
        {
            Put(text);
        }
    }

    // Puts what fits in place of the selection, and notes what did not.
    private void Put(string input)
    {
        // why: a box of one line keeps the first line only, and what that drops is not cut for length
        var line = AcceptsReturn ? -1 : input.AsSpan().IndexOfAny('\r', '\n');
        var wanted = line < 0 ? input : input[..line];
        var room = Math.Max(0, MaxLength - (Text?.Length ?? 0) + Math.Abs(SelectionEnd - SelectionStart));
        var fits = Start(wanted, room);

        // why: an empty SelectedText takes the selection away
        if (fits.Length > 0)
        {
            SelectedText = fits;
        }

        if (fits.Length < wanted.Length)
        {
            _cutAt = Text?.Length ?? 0;
            CutNote = string.Create(CultureInfo.InvariantCulture, $"The text was cut at {MaxLength:N0} characters.");
        }
        else if (fits.Length > 0)
        {
            // why: a text of the same length in place of the cut one leaves the length, by which the note goes, as it was
            (CutNote, _cutAt) = (null, 0);
        }
    }

    // The longest start of the text that has at most so many UTF-16 units and ends between two signs.
    private static string Start(string text, int most)
    {
        if (text.Length <= most)
        {
            return text;
        }

        var end = 0;
        for (var next = StringInfo.GetNextTextElementLength(text, end); end + next <= most; next = StringInfo.GetNextTextElementLength(text, end))
        {
            end += next;
        }

        return text[..end];
    }
}
