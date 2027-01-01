using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Reviews;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The diff. Its list is the only thing that scrolls up and down, so it draws only the rows in view.</summary>
internal sealed partial class ReviewPatchView : UserControl
{
    // A four-digit number and the sign: short numbers stand under long ones.
    private const int Digits = 4;

    private PhoneDiffViewModel? _diff;
    private object? _top;

    /// <summary>Gets the number and the sign in front of a line.</summary>
    public static FuncValueConverter<ReviewDiffLineViewModel, string> Gutter { get; } = new(static line =>
        line is null ? string.Empty : line.Number.ToString(CultureInfo.InvariantCulture).PadLeft(Digits) + " " + (line.Sign.Length == 0 ? " " : line.Sign));

    public ReviewPatchView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Follow(DataContext as PhoneDiffViewModel);
        Scroll.ScrollChanged += (_, e) =>
        {
            // why: only a scroll by a person says where they are; one that comes with a new size is what gets corrected
            if (e.ViewportDelta == default && e.ExtentDelta == default)
            {
                _top = Top();
            }
        };
        SizeChanged += (_, e) =>
        {
            if (e.PreviousSize.Width > 0 && e.WidthChanged && _top is { } top)
            {
                BringUp(top);
            }
        };
    }

    private void Follow(PhoneDiffViewModel? diff)
    {
        _diff?.BringUp = null;
        _diff = diff;
        _diff?.BringUp = BringUp;
    }

    // The row at the top of what shows.
    private object? Top() => List.GetRealizedContainers()
        .Where(c => c.TranslatePoint(new Point(0, c.Bounds.Height), Scroll) is { Y: > 0 })
        .MinBy(static c => c.Bounds.Y)?.DataContext;

    // why: the row has its place only after the next layout, and a row that isn't drawn yet is guessed at first
    private void BringUp(object row) => Dispatcher.UIThread.Post(
        () =>
        {
            if (_diff?.Rows.IndexOf(row) is not (>= 0 and var at))
            {
                return;
            }

            List.ScrollIntoView(at);
            UpdateLayout();
            if (List.ContainerFromIndex(at) is { } there && there.TranslatePoint(default, Scroll) is { } place)
            {
                Scroll.Offset = new Vector(0, Math.Max(0, Scroll.Offset.Y + place.Y));
            }

            _top = row;
        },
        DispatcherPriority.Background);

    private void OnTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: DiffBlockRow block } && e.Source is StyledElement { DataContext: ReviewDiffLineViewModel line })
        {
            e.Handled = true;
            block.Pick(line);
        }
    }
}
