using System.Collections.ObjectModel;
using Aw.Sindri.Contracts.Notices;

namespace Aw.Sindri.Ui.ViewModels.NeedsYou;

/// <summary>
/// The workflows' plain notices, newest first, apart from what needs an answer (issue 5814). "Clear all" names exactly the notices listed when it
/// was pressed, in one request; one that arrives meanwhile stays.
/// </summary>
/// <param name="clock">Reads the ages.</param>
/// <param name="send">Sends the clear; answers why it failed, or empty.</param>
internal sealed class NoticesViewModel(TimeProvider clock, Func<IReadOnlyList<ShownNotice>, Task<string>> send) : ObservableObject
{
    /// <summary>The most notices shown before "all N".</summary>
    internal const int Cap = 5;

    private IReadOnlyList<NeedsYouEntry> _all = [];
    private bool _expanded;

    /// <summary>The notices shown.</summary>
    public ObservableCollection<NoticeRow> Rows { get; } = [];

    /// <summary>How many notices there are.</summary>
    public int Count => _all.Count;

    /// <summary>True when there is a notice; the panel hides without one.</summary>
    public bool HasAny => Count > 0;

    /// <summary>"Notices · 3".</summary>
    public string Heading => Labels.NoticesHeading(Count);

    /// <summary>The button's words and its accessible name: "Clear all 389".</summary>
    public string ClearAllText => Labels.ClearAllNotices(Count);

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>The Dismiss buttons' words.</summary>
    public string DismissText => Labels.DismissNote;
#pragma warning restore CA1822, MA0041

    /// <summary>True when the cap leaves notices out.</summary>
    public bool HasOverflow => !_expanded && Count > Cap;

    /// <summary>"all 389 →"; empty without overflow.</summary>
    public string OverflowText => HasOverflow ? Labels.AllRows(Count) : "";

    /// <summary>False while a clear is on its way.</summary>
    public bool CanClear { get; private set => Set(ref field, value); } = true;

    /// <summary>Why the last clear failed; empty otherwise.</summary>
    public string Problem
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasProblem));
        }
    } = "";

    /// <summary>True when <see cref="Problem"/> shows.</summary>
    public bool HasProblem => Problem.Length > 0;

    /// <summary>Takes the notices as the list serves them now.</summary>
    /// <param name="notices">The notices.</param>
    internal void Update(IReadOnlyList<NeedsYouEntry> notices)
    {
        _all = [.. notices.OrderByDescending(static n => n.Since)];
        Draw();
    }

    /// <summary>Shows every notice.</summary>
    internal void ShowAll()
    {
        _expanded = true;
        Draw();
    }

    /// <summary>Clears every notice there is now.</summary>
    /// <returns>A task that completes when the send has answered.</returns>
    internal Task ClearAll() => Clear([.. _all.Select(static n => new ShownNotice(n.Id, n.Since))]);

    /// <summary>Clears one notice.</summary>
    /// <param name="row">The notice.</param>
    /// <returns>A task that completes when the send has answered.</returns>
    internal Task Dismiss(NoticeRow row) => Clear([new ShownNotice(row.Id, row.Since)]);

    private async Task Clear(IReadOnlyList<ShownNotice> shown)
    {
        if (shown.Count == 0 || !CanClear)
        {
            return;
        }

        (CanClear, Problem) = (false, "");
        try
        {
            Problem = await send(shown).ConfigureAwait(true);
        }
        finally
        {
            CanClear = true;
        }
    }

    private void Draw()
    {
        var now = clock.GetUtcNow();
        var old = Rows.ToDictionary(static r => r.Id, StringComparer.Ordinal);
        List<NoticeRow> next = [.. (_expanded ? _all : _all.Take(Cap)).Select(n =>
        {
            var row = new NoticeRow(n.Id, n.Title, n.Reason, n.Since == default ? "" : Labels.RowAge(now - n.Since), n.Since, n.Open?.Route ?? "", NeedsYouGrouping.WorkflowOf(n));
            return old.TryGetValue(row.Id, out var kept) && kept == row ? kept : row;   // an unchanged row keeps its controls, and focus
        })];
        Patch.To(Rows, next);
        foreach (var name in (string[])[nameof(Count), nameof(HasAny), nameof(Heading), nameof(ClearAllText), nameof(HasOverflow), nameof(OverflowText)])
        {
            OnChanged(name);
        }
    }
}
