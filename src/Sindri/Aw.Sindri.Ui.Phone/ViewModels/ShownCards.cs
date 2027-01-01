namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Brings a shown list to what was just read. A card that reads the same stays the same object, so what is typed or open on it stays on the screen.</summary>
internal static class ShownCards
{
    /// <summary>Takes out what is gone, puts in what is new and leaves the rest alone.</summary>
    /// <typeparam name="T">The card.</typeparam>
    /// <param name="shown">What the screen shows.</param>
    /// <param name="read">What was read, in its order.</param>
    /// <param name="key">Everything a card shows and does, as one text. Two cards with the same key are the same card.</param>
    internal static void Follow<T>(this IList<T> shown, IReadOnlyList<T> read, Func<T, string> key)
        where T : class => shown.Follow(read, key, key, static card => card);

    /// <summary>Does the same for what a card is made from, and makes only the cards that are new.</summary>
    /// <typeparam name="T">The card.</typeparam>
    /// <typeparam name="TRead">What a card is made from.</typeparam>
    /// <param name="shown">What the screen shows.</param>
    /// <param name="read">What was read, in its order.</param>
    /// <param name="key">A shown card's key.</param>
    /// <param name="readKey">The key of what was read.</param>
    /// <param name="make">Makes a card.</param>
    internal static void Follow<T, TRead>(this IList<T> shown, IReadOnlyList<TRead> read, Func<T, string> key, Func<TRead, string> readKey, Func<TRead, T> make)
        where T : class
    {
        // why: nearly every read holds what shows already
        if (IsSame(shown, read, key, readKey))
        {
            return;
        }

        var old = shown.ToArray();
        var from = Match(old, read, key, readKey);
        var stays = Staying(from, old.Length);
        for (var i = old.Length - 1; i >= 0; i--)
        {
            if (!stays[i])
            {
                shown.RemoveAt(i);
            }
        }

        // What stayed is in the read's order, so each place is either right already or takes the card that belongs there.
        for (var i = 0; i < from.Length; i++)
        {
            if (from[i] < 0 || !stays[from[i]])
            {
                shown.Insert(i, from[i] < 0 ? make(read[i]) : old[from[i]]);
            }
        }
    }

    private static bool IsSame<T, TRead>(IList<T> shown, IReadOnlyList<TRead> read, Func<T, string> key, Func<TRead, string> readKey)
    {
        if (shown.Count != read.Count)
        {
            return false;
        }

        for (var i = 0; i < read.Count; i++)
        {
            if (!string.Equals(key(shown[i]), readKey(read[i]), StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    // Where each card that was read stands in the old list, or -1 for a new one. Of two old cards with one key the first is taken first.
    private static int[] Match<T, TRead>(T[] old, IReadOnlyList<TRead> read, Func<T, string> key, Func<TRead, string> readKey)
    {
        var first = new Dictionary<string, int>(old.Length, StringComparer.Ordinal);
        var next = new int[old.Length];
        for (var i = old.Length - 1; i >= 0; i--)
        {
            var name = key(old[i]);
            next[i] = first.GetValueOrDefault(name, -1);
            first[name] = i;
        }

        var from = new int[read.Count];
        for (var i = 0; i < from.Length; i++)
        {
            var name = readKey(read[i]);
            from[i] = first.GetValueOrDefault(name, -1);
            if (from[i] >= 0)
            {
                first[name] = next[from[i]];
            }
        }

        return from;
    }

    // The most old cards that can stay where they are: the longest run of them that the read has in the same order. Every other one is taken out, which
    // closes what is open on it, so one card that goes to the end leaves the rest alone.
    private static bool[] Staying(int[] from, int count)
    {
        var ends = new List<int>();   // for each length, the place in the read where the run with the lowest last card ends
        var before = new int[from.Length];
        for (var i = 0; i < from.Length; i++)
        {
            if (from[i] < 0)
            {
                continue;
            }

            var (low, high) = (0, ends.Count);
            while (low < high)
            {
                var middle = (low + high) / 2;
                (low, high) = from[ends[middle]] < from[i] ? (middle + 1, high) : (low, middle);
            }

            before[i] = low > 0 ? ends[low - 1] : -1;
            if (low == ends.Count)
            {
                ends.Add(i);
            }
            else
            {
                ends[low] = i;
            }
        }

        var stays = new bool[count];
        for (var i = ends.Count > 0 ? ends[^1] : -1; i >= 0; i = before[i])
        {
            stays[from[i]] = true;
        }

        return stays;
    }
}
