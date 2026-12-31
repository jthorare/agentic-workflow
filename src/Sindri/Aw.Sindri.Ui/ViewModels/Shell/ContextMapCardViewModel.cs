using Aw.Kernel;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// The Health page's Context map card (code index spec 6.4, F1P-c): the map's publish state in one word with its glyph, then Sindri's sentences
/// (which repos wait, or the stale commits). It reads GET /sindri/context/map/publish with the other followed views and shows nothing while no
/// map exists or the read is refused (a session-less app is the human, so a refusal is "not served yet", not a state).
/// </summary>
/// <param name="api">Its API.</param>
internal sealed class ContextMapCardViewModel(ISindriApi api) : ObservableObject
{
    private int _reads;
    /// <summary>True once a read answered: the card shows nothing before that.</summary>
    public bool IsVisible { get; private set => Set(ref field, value); }

    /// <summary>The state in words ("Held for the code index").</summary>
    public string State { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The state's glyph, drawn before the word (§11.3): a word always comes with it, never colour alone.</summary>
    public StateGlyph Glyph { get; private set => Set(ref field, value); }

    /// <summary>Sindri's sentences for the state, at most two repos and then "and N more".</summary>
    public IReadOnlyList<string> Lines { get; private set => Set(ref field, value); } = [];

    /// <summary>The card as one accessible name: the state, then the sentences.</summary>
    public string Name { get; private set => Set(ref field, value); } = Labels.ContextMapCard;

    /// <summary>Reads the publish state and shows it; a refusal or a failed read hides the card.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal Task Refresh(Uri url, CancellationToken cancellationToken) => TryRefresh(url, cancellationToken);

    /// <summary>Reads the publish state, shows it, and reports whether the read settled.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when the read settled (published or confirmed not found); false on transient failure or when superseded.</returns>
    internal async Task<bool> TryRefresh(Uri url, CancellationToken cancellationToken)
    {
        var generation = ++_reads;
        var read = await api.MapPublish(url, cancellationToken).ConfigureAwait(true);
        if (generation != _reads)
        {
            return false;
        }

        if (read.IsError)
        {
            Hide();
            return read.Error.Kind == ErrorKind.NotFound;
        }

        Show(read.Value);
        return true;
    }

    private void Show(MapPublishView view)
    {
        var word = Labels.MapPublishWord(view.State, view.Word);
        State = word;
        Glyph = GlyphOf(view.State);
        // A settled map compares two snapshots, never the index with the live branch tip.
        Lines = view.State switch
        {
            // Only the timed-out publication ends with a catch-up claim. Keep any notices before it.
            "published" when string.Equals(view.Reason, "TimedOut", StringComparison.Ordinal) =>
                [.. view.Lines.SkipLast(1), Labels.MapPublication(view.Version, view.PublishedAt)],
            "published" or "published-stale" or "published-without-waiting" or "published-by-hand" when view.PublishedAt.HasValue =>
                [Labels.MapPublication(view.Version, view.PublishedAt), .. view.Lines],
            _ => view.Lines,
        };
        Name = Labels.ContextMapCard + ": " + word + (Lines.Count == 0 ? string.Empty : ". " + string.Join(' ', Lines));
        IsVisible = true;
    }

    private void Hide()
    {
        IsVisible = false;
        State = string.Empty;
        Glyph = StateGlyph.None;
        Lines = [];
        Name = Labels.ContextMapCard;
    }

    // A map that is current and matches is ok; one held for the index waits (⌛); one that needs a look (overdue, answers from another commit) is ◇.
    private static StateGlyph GlyphOf(string state) => state switch
    {
        "held" => StateGlyph.Stale,
        "overdue" or "published-stale" => StateGlyph.Profile,
        _ => StateGlyph.Ok,
    };
}
