using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The cards of Needs You as the screen shows them. While a person touches one or types in one, no card moves: one that is gone stays, and a new one waits at the
/// end. It also knows when the list last moved, because a tap right after that may have been meant for another card.
/// </summary>
internal sealed class SteadyCards(TimeProvider clock)
{
    /// <summary>How long after a move a tap may still be meant for what was there before.</summary>
    internal static readonly TimeSpan Settles = TimeSpan.FromMilliseconds(500);

    private readonly ObservableCollection<NeedsYouCard> _shown = [];
    private IReadOnlyList<NeedsYouCard> _read = [];
    private bool _held;
    private long? _moved;

    /// <summary>Gets what the screen shows.</summary>
    internal IReadOnlyList<NeedsYouCard> Shown => _shown;

    /// <summary>Gets how many cards the last read holds.</summary>
    internal int Waiting => _read.Count;

    /// <summary>Gets a value indicating whether the list moved a moment ago.</summary>
    internal bool JustMoved => _moved is { } at && clock.GetElapsedTime(at) < Settles;

    /// <summary>A card grew where it stands, which pushes the ones under it down: a tap right after counts as one after a move.</summary>
    internal void Grew() => _moved = clock.GetTimestamp();

    /// <summary>An answer to a row was taken: what was typed for it is done with.</summary>
    /// <param name="row">The row's id.</param>
    /// <param name="key">The card the answer was tapped on.</param>
    internal void Answered(string row, string key)
    {
        // why: a card drawn while the answer was on its way holds the same text, flagged, unless the person has typed in it since
        foreach (var card in _shown.Where(c => string.Equals(c.Id, row, StringComparison.Ordinal) && (c.Draft.Changed || string.Equals(c.Key, key, StringComparison.Ordinal))))
        {
            card.Reply = string.Empty;
        }
    }

    /// <summary>Tells whether a card still waits, with nothing on it changed.</summary>
    /// <param name="key">The card's key.</param>
    /// <returns>True when the last read holds it.</returns>
    internal bool StillWaits(string key) => _read.Any(c => string.Equals(c.Key, key, StringComparison.Ordinal));

    /// <summary>Follows a read.</summary>
    /// <param name="read">What waits, in its order.</param>
    internal void Follow(IReadOnlyList<NeedsYouCard> read)
    {
        _read = read;
        Draw();
    }

    /// <summary>Keeps the cards where they are, or lets them take their places again.</summary>
    /// <param name="on">Whether a person is touching a card or typing in one.</param>
    internal void Hold(bool on)
    {
        if (_held == on)
        {
            return;
        }

        _held = on;
        if (!on)
        {
            Draw();
        }
    }

    private void Draw()
    {
        if (_held)
        {
            var ids = _shown.Select(static c => c.Id).ToHashSet(StringComparer.Ordinal);
            _shown.Follow([.. _shown, .. _read.Where(c => !ids.Contains(c.Id))], static c => c.Key);
            return;
        }

        var before = _shown.ToList();
        var same = new HashSet<NeedsYouCard>(before, ReferenceEqualityComparer.Instance);
        var rows = before.ToLookup(static c => c.Id, StringComparer.Ordinal);
        foreach (var card in _read.Where(c => !same.Contains(c)))
        {
            // What was typed stays with the row. The card knows whether it still asks what it was typed for.
            if (rows[card.Id].FirstOrDefault() is { } was)
            {
                card.TakeDraft(was);
            }
        }

        _shown.Follow(_read, static c => c.Key);

        // The first list replaces nothing, so no finger was on its way to something else.
        if (before.Count > 0 && !before.SequenceEqual(_shown, ReferenceEqualityComparer.Instance))
        {
            _moved = clock.GetTimestamp();
        }
    }
}
