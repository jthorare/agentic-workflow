using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Brings a shown list to what was just read. A card with the same key stays the same object, so what is typed or open on it stays on the screen.</summary>
internal static class ShownCards
{
    /// <summary>Takes out what is gone, puts in what is new and leaves the rest alone.</summary>
    /// <typeparam name="T">The card.</typeparam>
    /// <param name="shown">What the screen shows.</param>
    /// <param name="read">What was read, in its order.</param>
    /// <param name="key">What makes two cards the same card, as one text. The shown object stays. A key of everything a card shows and does replaces a changed card; a key
    /// that is only its id keeps the object, and the caller then gives it the new words.</param>
    internal static void Follow<T>(this ObservableCollection<T> shown, IReadOnlyList<T> read, Func<T, string> key)
        where T : class
    {
        var old = shown.ToList();
        var next = new List<T>(read.Count);
        foreach (var card in read)
        {
            var at = old.FindIndex(o => string.Equals(key(o), key(card), StringComparison.Ordinal));
            next.Add(at < 0 ? card : old[at]);
            if (at >= 0)
            {
                old.RemoveAt(at);
            }
        }

        foreach (var gone in old)
        {
            shown.RemoveAt(At(shown, gone));
        }

        for (var i = 0; i < next.Count; i++)
        {
            var at = At(shown, next[i]);
            if (at < 0)
            {
                shown.Insert(i, next[i]);
            }
            else if (at != i)
            {
                shown.Move(at, i);
            }
        }
    }

    // why: the cards are records, and two equal ones are still two cards
    private static int At<T>(ObservableCollection<T> shown, T card)
        where T : class
    {
        for (var i = 0; i < shown.Count; i++)
        {
            if (ReferenceEquals(shown[i], card))
            {
                return i;
            }
        }

        return -1;
    }
}
