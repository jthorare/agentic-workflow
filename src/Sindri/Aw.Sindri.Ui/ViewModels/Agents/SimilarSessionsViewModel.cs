using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.ViewModels.Components;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The warning of the New agent form (issue 6113): the live sessions already on the work the form names, before anything starts.</summary>
internal sealed class SimilarSessionsViewModel : ObservableObject
{
    private const int Shown = 3;

    private readonly HashSet<string> _said = new(StringComparer.Ordinal);
    private IReadOnlyList<ComposedBoardView> _boards = [];
    private IReadOnlyList<SessionRowView> _live = [];
    private string _text = string.Empty;
    private string _repo = string.Empty;

    /// <summary>The sessions to name, three at most.</summary>
    public IReadOnlyList<SimilarSessionRow> Rows { get; private set => Set(ref field, value); } = [];

    /// <summary>"and 2 more"; empty when all are listed.</summary>
    public string MoreText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the warning shows.</summary>
    public bool HasRows => Rows.Count > 0;

    /// <summary>True when more sessions match than are listed.</summary>
    public bool HasMore => MoreText.Length > 0;

#pragma warning disable CA1822, MA0041 // why: the view binds this as an instance property
    /// <summary>The warning's heading.</summary>
    public string Heading => Labels.NewAgentSimilarHeading;
#pragma warning restore CA1822, MA0041

    /// <summary>The live region that says a session once, when the warning first names it.</summary>
    public LiveAnnouncer Voice { get; } = new(Labels.NewAgentSimilarHeading);

    /// <summary>Drops the list and what was said, so the next read starts over.</summary>
    internal void Forget()
    {
        _said.Clear();
        Voice.Quiet();
        Take([], []);
    }

    /// <summary>Takes what a read says.</summary>
    /// <param name="boards">The boards with their cards.</param>
    /// <param name="live">The live sessions.</param>
    internal void Take(IReadOnlyList<ComposedBoardView> boards, IReadOnlyList<SessionRowView> live)
    {
        (_boards, _live) = (boards, live);
        Draw();
    }

    /// <summary>Takes what the form now says.</summary>
    /// <param name="text">The text that names the work.</param>
    /// <param name="repo">The chosen repo, or null.</param>
    internal void Check(string text, string? repo)
    {
        (_text, _repo) = (text, repo ?? string.Empty);
        Draw();
    }

    private void Draw()
    {
        var found = SimilarSessions.Find(TicketRefs.Find(_text), _repo, _boards, _live);
        MoreText = found.Count > Shown ? Labels.NewAgentSimilarMore(found.Count - Shown) : string.Empty;
        OnChanged(nameof(HasMore));
        IReadOnlyList<SimilarSessionRow> rows = [.. found.Take(Shown)];
        IReadOnlyList<SimilarSessionRow> kept = [.. rows.Select(Keep)];
        if (!kept.SequenceEqual(Rows))   // the same rows stay, so a focused button is not rebuilt on each key or read
        {
            Rows = kept;
            OnChanged(nameof(HasRows));
            Say();
        }
    }

    // a session already shown keeps its row and takes the new words
    private SimilarSessionRow Keep(SimilarSessionRow fresh)
    {
        if (Rows.FirstOrDefault(r => string.Equals(r.Ref, fresh.Ref, StringComparison.Ordinal)) is not { } shown)
        {
            return fresh;
        }

        shown.Take(fresh);
        return shown;
    }

    private void Say()
    {
        var fresh = Rows.Where(r => _said.Add(r.Ref)).Select(r => r.Spoken).ToList();
        if (fresh.Count > 0)
        {
            Voice.Say(Heading + ": " + string.Join(". ", fresh));
        }
    }
}
