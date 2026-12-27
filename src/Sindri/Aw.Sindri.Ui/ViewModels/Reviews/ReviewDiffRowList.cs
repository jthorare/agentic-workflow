using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// The diff's flat rows (#2776), changed a range at a time: a group that folds drops its rows in one Remove, a group that opens adds them in one Add.
/// The rows around keep their containers, so a focused group header stays focused and the scroll stays put.
/// </summary>
internal sealed class ReviewDiffRowList : ObservableCollection<ReviewDiffRow>
{
    /// <summary>Puts <paramref name="rows"/> in place of the <paramref name="count"/> rows from <paramref name="index"/>: one Remove, then one Add.</summary>
    /// <param name="index">The first row replaced.</param>
    /// <param name="count">How many rows go.</param>
    /// <param name="rows">The rows that come in.</param>
    internal void Replace(int index, int count, IReadOnlyList<ReviewDiffRow> rows)
    {
        CheckReentrancy();
        if (count > 0)
        {
            var removed = new List<ReviewDiffRow>(count);
            for (var i = 0; i < count; i++)
            {
                removed.Add(Items[index]);
                Items.RemoveAt(index);
            }

            Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed, index));
        }

        if (rows.Count > 0)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                Items.Insert(index + i, rows[i]);
            }

            Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, rows.ToList(), index));
        }
    }

    /// <summary>
    /// Makes the <paramref name="count"/> rows from <paramref name="index"/> read as <paramref name="rows"/>, keeping each row that shows the same thing. The rows
    /// in view keep their containers, so the scroll can hold them where they are when rows come in above (findings that arrive).
    /// </summary>
    /// <param name="index">The first row of the range.</param>
    /// <param name="count">How many rows the range has now.</param>
    /// <param name="rows">What it reads as afterwards.</param>
    internal void Patch(int index, int count, IReadOnlyList<ReviewDiffRow> rows)
    {
        var end = index + count;
        var at = index;
        foreach (var row in rows)
        {
            while (at < end && Items[at] is ReviewDiffFindingRow && !Items[at].Shows(row))
            {
                Replace(at, 1, []);
                end--;
            }

            if (at < end && Items[at].Shows(row))
            {
                at++;
                continue;
            }

            var taken = row is not ReviewDiffFindingRow && at < end ? 1 : 0;
            Replace(at, taken, [row]);
            end += 1 - taken;
            at++;
        }

        Replace(at, end - at, []);
    }

    /// <summary>All the rows, at once: one Reset.</summary>
    /// <param name="rows">The new rows.</param>
    internal void ResetTo(IReadOnlyList<ReviewDiffRow> rows)
    {
        CheckReentrancy();
        Items.Clear();
        foreach (var row in rows)
        {
            Items.Add(row);
        }

        Raise(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    private void Raise(NotifyCollectionChangedEventArgs change)
    {
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(change);
    }
}
