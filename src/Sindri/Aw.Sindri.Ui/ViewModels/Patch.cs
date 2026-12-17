using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>
/// Keeps a bound list's items in place across a re-read (UI spec §3.3: "a refresh never moves focus"). The list stays the
/// same object and only what differs is removed, inserted or moved, so the controls built for the items that remain are
/// not rebuilt and a control with focus keeps it.
/// </summary>
internal static class Patch
{
    /// <summary>Makes <paramref name="list"/> hold <paramref name="target"/>, in its order, touching only the differences (items compare by reference).</summary>
    /// <param name="list">The bound list.</param>
    /// <param name="target">What it should hold; instances already in the list are the ones to keep.</param>
    /// <typeparam name="T">The item type.</typeparam>
    internal static void To<T>(ObservableCollection<T> list, IReadOnlyList<T> target)
        where T : class => To(list, target, stays: null);

    /// <summary>As <see cref="To{T}(ObservableCollection{T}, IReadOnlyList{T})"/>, and one item is never moved: the others move around it. A moved item's controls are built again, so this is the one that holds focus.</summary>
    /// <param name="list">The bound list.</param>
    /// <param name="target">What it should hold; instances already in the list are the ones to keep.</param>
    /// <param name="stays">The item to leave in place; null, or one that isn't in both lists, changes nothing.</param>
    /// <typeparam name="T">The item type.</typeparam>
    internal static void To<T>(ObservableCollection<T> list, IReadOnlyList<T> target, T? stays)
        where T : class
    {
        var keep = new HashSet<T>(target, ReferenceEqualityComparer.Instance);
        for (var i = list.Count - 1; i >= 0; i--)
        {
            if (!keep.Contains(list[i]))
            {
                list.RemoveAt(i);
            }
        }

        for (var i = 0; i < target.Count; i++)
        {
            if (stays is not null && ReferenceEquals(target[i], stays))
            {
                MoveBehind(list, stays, i);
            }

            if (i < list.Count && ReferenceEquals(list[i], target[i]))
            {
                continue;
            }

            var at = IndexOf(list, target[i], i);
            if (at >= 0)
            {
                list.Move(at, i);
            }
            else
            {
                list.Insert(i, target[i]);
            }
        }
    }

    // Everything before 'at' is in its place already, so what still sits between there and the item belongs after it.
    private static void MoveBehind<T>(ObservableCollection<T> list, T item, int at)
        where T : class
    {
        for (var between = IndexOf(list, item, at) - at; between > 0; between--)
        {
            list.Move(at, list.Count - 1);
        }
    }

    private static int IndexOf<T>(ObservableCollection<T> list, T item, int from)
        where T : class
    {
        for (var i = from; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], item))
            {
                return i;
            }
        }

        return -1;
    }
}
