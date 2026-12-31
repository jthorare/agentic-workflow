using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Sindri.Contracts.CodeIndex;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// Health's Code index card (code-index spec §7.3, CI-10b): one line per repo in scope from GET /sindri/code-index/status, the words keyed by the
/// index's state. Followed like the other views: read on connect and after every event, never folded.
/// </summary>
/// <param name="api">The API.</param>
/// <param name="clock">For the age of an index.</param>
internal sealed class CodeIndexCardViewModel(ISindriApi api, TimeProvider clock) : ObservableObject
{
    private const int ShortSha = 7;

    // The layers every line names; any other layer (clones, deps) appears only when it needs a look.
    private static readonly string[] _named = ["structure", "graph", "embeddings"];

    /// <summary>The card's heading.</summary>
    public string Heading { get; } = Labels.CodeIndexCard;

    /// <summary>The lines, one per repo; empty when none is in scope or nothing has been read.</summary>
    public IReadOnlyList<CodeIndexLine> Lines { get; private set => Set(ref field, value); } = [];

    /// <summary>What shows instead of lines: the reading, none-in-scope or unreadable words; empty while lines show.</summary>
    public string Message { get; private set => Set(ref field, value); } = Labels.ReadingCodeIndex;

    /// <summary>True when there is a message to show.</summary>
    public bool HasMessage => Message.Length > 0;

    /// <summary>The command that resumes the paused service, once for the whole card; empty when no repo is paused.</summary>
    public string PausedCommand { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when a line is paused, so the card's foot names the command.</summary>
    public bool HasPausedCommand => PausedCommand.Length > 0;

    /// <summary>The words above the command.</summary>
    public string PausedNote { get; } = Labels.CodeIndexPausedNote;

    /// <summary>The state in a word at the heading's right: "ok" or "needs a look"; empty with no lines.</summary>
    public string Word { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The mark beside <see cref="Word"/> (#4331): the ok check for "ok", the attention mark for "needs a look", none while building or queued and with no lines.</summary>
    public StateGlyph Glyph
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasGlyph));
        }
    } = StateGlyph.None;

    /// <summary>True when there is a mark to draw, so a card with none leaves no gap before its word.</summary>
    public bool HasGlyph => Glyph != StateGlyph.None;

    private HashSet<string> _reported = new(StringComparer.Ordinal);
    private List<(CodeIndexRepoView Repo, CodeIndexHealthView? Health)> _rows = [];

    /// <summary>Keep the build details but omit a lag warning already shown verbatim above the cards.</summary>
    /// <param name="problems">The current status response. The cards and status can arrive in either order.</param>
    internal void ShowDiagnostics(IReadOnlyList<HealthProblemLine> problems)
    {
        var reported = problems.Where(static p => p.IsIndexBehind).Select(static p => p.Text).ToHashSet(StringComparer.Ordinal);
        if (!_reported.SetEquals(reported))
        {
            _reported = reported;
            ShowRows();
        }
    }

    /// <summary>Omit the second warning mark only when every flagged repo has its own diagnostic up front.</summary>
    public bool ShowCardStatus { get; private set => Set(ref field, value); } = true;

    private void ShowRows()
    {
        Lines = [.. _rows.Select(v => new CodeIndexLine(Line(v.Repo, v.Health)))];
        var flagged = _rows.Where(v => v.Health?.NeedsLook == true).ToList();
        ShowCardStatus = flagged.Count == 0 || flagged.Exists(v => !Reported(v.Health));
    }

    private bool Reported(CodeIndexHealthView? health) =>
        health is { Paused: false, LookWords: { } words } && string.Equals(health.State, "stale", StringComparison.Ordinal) && _reported.Contains(words);

    // The newest read's number: an older read that answers late shows nothing over a newer one's.
    private int _reads;

    private bool IsOld(int round, CancellationToken cancellationToken) => round != _reads || cancellationToken.IsCancellationRequested;

    /// <summary>Reads the status and shows it.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal async Task Refresh(Uri url, CancellationToken cancellationToken)
    {
        var round = ++_reads;
        var read = await api.CodeIndexStatus(url, cancellationToken).ConfigureAwait(true);
        if (IsOld(round, cancellationToken))
        {
            return;   // a newer read started, or this one was cancelled: its answer is old
        }

        if (read.IsError)
        {
            _rows = [];
            Lines = [];
            Word = string.Empty;
            Glyph = StateGlyph.None;
            ShowCommand(paused: false);
            Show(Labels.CodeIndexUnreadable);
            return;
        }

        var repos = read.Value.Repos;
        var health = (read.Value.Health ?? []).ToDictionary(h => h.Repo, StringComparer.Ordinal);
        var views = repos.Select(r => (Repo: r, Health: health.GetValueOrDefault(r.Repo))).ToList();
        _rows = views;
        ShowRows();
        Word = repos.Count == 0 ? string.Empty : WordOf(views);
        Glyph = GlyphOf(Word);
        ShowCommand(views.Exists(static v => IsPaused(StateOf(v.Repo, v.Health), v.Health)));
        Show(repos.Count == 0 ? Labels.CodeIndexNone : string.Empty);
    }

    private void ShowCommand(bool paused)
    {
        PausedCommand = paused ? Labels.CodeIndexResumeCommand : string.Empty;
        OnChanged(nameof(HasPausedCommand));
    }

    private void Show(string message)
    {
        Message = message;
        OnChanged(nameof(HasMessage));
    }

    // The server's needsLook is the only look (#3430): the card keeps no list of state words. With no repo flagged, a build running reads "building"
    // and a build queued "build queued"; everything else is "ok". A repo with no health row (a server that predates it) is not a look.
    private static string WordOf(List<(CodeIndexRepoView Repo, CodeIndexHealthView? Health)> views)
    {
        if (views.Count > 0 && views.TrueForAll(static v => Is(v, "off")))
        {
            return Labels.CodeIndexOff;
        }

        if (views.Exists(static v => v.Health?.NeedsLook == true))
        {
            return Labels.CodeIndexNeedsLook;
        }

        if (views.Exists(static v => Is(v, "building")))
        {
            return Labels.CodeIndexBuilding;
        }

        return views.Exists(static v => Is(v, "queued")) ? Labels.CodeIndexQueued : Labels.CodeIndexOk;
    }

    // ok draws the check and needs a look the attention mark; building, build queued and no word draw none.
    private static StateGlyph GlyphOf(string word) => word switch
    {
        Labels.CodeIndexOk => StateGlyph.Ok,
        Labels.CodeIndexNeedsLook => StateGlyph.Warning,
        _ => StateGlyph.None,
    };

    private static bool Is((CodeIndexRepoView Repo, CodeIndexHealthView? Health) view, string state) => string.Equals(StateOf(view.Repo, view.Health), state, StringComparison.Ordinal);

    private static bool One(string state, params string[] words) => words.Contains(state, StringComparer.Ordinal);

    // stale, building, waiting, queued, unbuildable and off override the file state; the other health states are the file's own.
    private static string StateOf(CodeIndexRepoView repo, CodeIndexHealthView? health) =>
        health is { } h && One(h.State, "stale", "building", "waiting", "queued", "unbuildable", "off") ? h.State : repo.State;

    private string Line(CodeIndexRepoView repo, CodeIndexHealthView? health)
    {
        if (repo.Commit is not { Length: > 0 } commit)
        {
            return NoCommitLine(repo, health);
        }

        var age = repo.BuiltAt is { } built ? ", " + Labels.CodeIndexAge(clock.GetUtcNow() - built) : string.Empty;
        var state = StateSuffix(repo, health);
        var shown = repo.Layers.Where(Shown).Select(l => Words(l, health)).ToList();
        if (health?.EmbeddingsPercent is { } percent && !repo.Layers.Any(static l => string.Equals(l.Layer, "embeddings", StringComparison.Ordinal)))
        {
            shown.Add(Labels.CodeIndexEmbeddings(percent));
        }

        var layers = string.Join(" · ", shown);
        return repo.Repo + " @ " + commit[..Math.Min(ShortSha, commit.Length)] + age + state + (layers.Length == 0 ? string.Empty : ", " + layers);
    }

    private string StateSuffix(CodeIndexRepoView repo, CodeIndexHealthView? health)
    {
        var state = StateOf(repo, health);
        return Reported(health) || string.Equals(state, "ok", StringComparison.Ordinal) ? string.Empty : " (" + StateWords(state, health) + ")";
    }

    // A repo with no commit: the server's look words when it flags the repo and no pause holds the build (#3515: a flagged repo with no build yet never reads as plain "build queued"),
    // else the state's words; "build queued" reads "first build queued" here, since a repo never built has no rebuild to wait for (#3602).
    private static string NoCommitLine(CodeIndexRepoView repo, CodeIndexHealthView? health)
    {
        if (health is { NeedsLook: true, Paused: false, LookWords: { Length: > 0 } lookWords })
        {
            return lookWords;
        }

        var word = StateWords(StateOf(repo, health), health);
        return repo.Repo + ": " + (string.Equals(word, Labels.CodeIndexQueued, StringComparison.Ordinal) ? Labels.CodeIndexFirstBuildQueued : word);
    }

    private static bool Shown(CodeIndexLayerView layer) => _named.Contains(layer.Layer, StringComparer.Ordinal) || !One(layer.State, "ok", "disabled");

    private static bool IsPaused(string state, CodeIndexHealthView? health) => health?.Paused == true && One(state, "missing", "stale", "waiting", "queued");

    // While waiting, the server's own words ("retrying in N min") replace the state's.
    // While paused, no retry or build comes: the line names the pause instead of promising one (#3561).
    private static string StateWords(string state, CodeIndexHealthView? health) => IsPaused(state, health)
        ? (One(state, "waiting", "queued") ? string.Empty : Labels.CodeIndexState(state) + " · ") + Labels.CodeIndexPaused
        : string.Equals(state, "waiting", StringComparison.Ordinal) && health?.Waiting is { Length: > 0 } waiting ? waiting : Labels.CodeIndexState(state);

    // The health's percent is the server's figure for the embeddings layer; the layer's own detail is the fallback.
    private static string Words(CodeIndexLayerView layer, CodeIndexHealthView? health) =>
        Labels.CodeIndexLayer(layer.Layer, layer.State, layer.Code, string.Equals(layer.Layer, "embeddings", StringComparison.Ordinal) ? health?.EmbeddingsPercent ?? Percent(layer) : Percent(layer));

    // The embeddings layer says "31 of 100 embedded"; that is the only percentage the status view carries.
    private static Regex Embedded { get; } = new(@"^(?<done>\d+) of (?<all>\d+) embedded$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking, Regex.InfiniteMatchTimeout);

    private static int? Percent(CodeIndexLayerView layer)
    {
        if (!string.Equals(layer.State, "pending", StringComparison.Ordinal) || Embedded.Match(layer.Detail) is not { Success: true } m
            || !long.TryParse(m.Groups["done"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var done)
            || !long.TryParse(m.Groups["all"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var all) || all <= 0)
        {
            return null;
        }

        return (int)Math.Min(100, done * 100 / all);
    }
}
