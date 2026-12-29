using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>
/// Keeps a bound list's items in place across a re-read (UI spec §3.3: "a refresh never moves focus"). The list stays the
/// same object and only what differs is removed, inserted or moved, so the controls built for the items that remain are
/// not rebuilt and a control with focus keeps it. As few items as possible move, because a moved item's controls are built again.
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
        DropGone(list, target);
        Reorder(list, target, stays);
        for (var i = 0; i < target.Count; i++)
        {
            if (i >= list.Count || !ReferenceEquals(list[i], target[i]))
            {
                list.Insert(i, target[i]);
            }
        }
    }

    // Removes what the target doesn't hold, and an item's second place when the target holds it once.
    private static void DropGone<T>(ObservableCollection<T> list, IReadOnlyList<T> target)
        where T : class
    {
        var wanted = new Dictionary<T, int>(ReferenceEqualityComparer.Instance);
        foreach (var item in target)
        {
            wanted[item] = wanted.GetValueOrDefault(item) + 1;
        }

        for (var i = list.Count - 1; i >= 0; i--)
        {
            var left = wanted.GetValueOrDefault(list[i]);
            if (left > 0)
            {
                wanted[list[i]] = left - 1;
            }
            else
            {
                list.RemoveAt(i);
            }
        }
    }

    // Brings the items the list holds into the target's order: the longest run of them that is in order already stays, and every other item moves once.
    private static void Reorder<T>(ObservableCollection<T> list, IReadOnlyList<T> target, T? stays)
        where T : class
    {
        var places = Places(list, target);
        var still = LongestInOrder(places, stays is null ? -1 : places.FindIndex(place => ReferenceEquals(list[place], stays)));
        if (still.Count == places.Count)
        {
            return;
        }

        List<int> now = [.. Enumerable.Range(0, list.Count)];   // the places the items had, in the order they have now
        for (var i = places.Count - 1; i >= 0; i--)
        {
            if (still.Contains(i))
            {
                continue;
            }

            var at = now.IndexOf(places[i]);
            var next = i + 1 < places.Count ? now.IndexOf(places[i + 1]) : now.Count;
            var to = at < next ? next - 1 : next;
            if (at != to)
            {
                list.Move(at, to);
                now.RemoveAt(at);
                now.Insert(to, places[i]);
            }
        }
    }

    // Where the list holds each of the target's items, in the target's order; an item it doesn't hold has no place.
    private static List<int> Places<T>(ObservableCollection<T> list, IReadOnlyList<T> target)
        where T : class
    {
        var held = new Dictionary<T, Queue<int>>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < list.Count; i++)
        {
            if (!held.TryGetValue(list[i], out var at))
            {
                held[list[i]] = at = new Queue<int>();
            }

            at.Enqueue(i);
        }

        var places = new List<int>(list.Count);
        foreach (var item in target)
        {
            if (held.TryGetValue(item, out var at) && at.TryDequeue(out var place))
            {
                places.Add(place);
            }
        }

        return places;
    }

    // The indexes of the longest rising run in 'places'. One that has to be in it leaves out what is on its wrong side.
    private static HashSet<int> LongestInOrder(List<int> places, int with)
    {
        var ends = new List<int>();   // the index that ends the best run of each length
        var before = new int[places.Count];
        for (var i = 0; i < places.Count; i++)
        {
            if (with >= 0 && i != with && (i < with) != (places[i] < places[with]))
            {
                continue;
            }

            var length = LengthBefore(places, ends, places[i]);
            before[i] = length > 0 ? ends[length - 1] : -1;
            if (length == ends.Count)
            {
                ends.Add(i);
            }
            else
            {
                ends[length] = i;
            }
        }

        var run = new HashSet<int>();
        for (var i = ends.Count > 0 ? ends[^1] : -1; i >= 0; i = before[i])
        {
            _ = run.Add(i);
        }

        return run;
    }

    // How long the longest run is that 'place' can go on: the ends rise with the length, so halving finds it.
    private static int LengthBefore(List<int> places, List<int> ends, int place)
    {
        var (low, high) = (0, ends.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            (low, high) = places[ends[middle]] < place ? (middle + 1, high) : (low, middle);
        }

        return low;
    }
}
