using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>A fold under the rows ("Finished", "Hidden"): closed until opened, and kept open across reads.</summary>
internal sealed class ProjectFoldViewModel : ObservableObject
{
    private bool? _openBeforeSearch;
    private string _openedForQuery = string.Empty;
    private bool _settingBySearch;
    private bool _toggledDuringSearch;

    internal ProjectFoldViewModel(string title, string why)
    {
        (Title, Why) = (title, why);
    }

    /// <summary>The fold's title.</summary>
    public string Title { get; }

    /// <summary>"Finished (3)": the disclosure's words.</summary>
    public string Heading => Labels.ProjectFoldHeading(Title, Count);

    /// <summary>Why these cards are here; empty for none.</summary>
    public string Why { get; }

    /// <summary>How many cards.</summary>
    public int Count => Cards.Count;

    /// <summary>True when there are cards: a fold with none is not drawn.</summary>
    public bool IsVisible => Count > 0;

    /// <summary>True while the fold is open. Public set: the Expander's IsExpanded writes it back (TwoWay), so a click, Enter or Space on the fold moves it.</summary>
    public bool IsOpen
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            if (!_settingBySearch && _openBeforeSearch is not null)
            {
                _toggledDuringSearch = true;
            }
        }
    }

    /// <summary>The cards, as the server orders them.</summary>
    public ObservableCollection<ProjectCardViewModel> Cards { get; } = [];

    /// <summary>Opens or closes the fold.</summary>
    internal void Toggle() => IsOpen = !IsOpen;

    /// <summary>Opens the fold once per search query when it has matches; when search clears, restores it unless the person toggled it since the last such opening (#2965).</summary>
    internal void SetSearchOpen(string query)
    {
        if (query.Length == 0)
        {
            if (_openBeforeSearch is { } was)
            {
                var toggled = _toggledDuringSearch;
                (_openBeforeSearch, _openedForQuery, _toggledDuringSearch) = (null, string.Empty, false);
                if (!toggled)
                {
                    SetOpenBySearch(was);
                }
            }

            return;
        }

        _openBeforeSearch ??= IsOpen;
        if (Count > 0 && !string.Equals(_openedForQuery, query, StringComparison.Ordinal))
        {
            (_openedForQuery, _toggledDuringSearch) = (query, false);   // new words open it again, so an earlier click no longer counts
            SetOpenBySearch(open: true);
        }
    }

    /// <summary>Shows these cards.</summary>
    /// <param name="cards">The cards, in order.</param>
    internal void Show(IReadOnlyList<ProjectCardViewModel> cards)
    {
        Patch.To(Cards, cards);
        OnChanged(nameof(Count));
        OnChanged(nameof(Heading));
        OnChanged(nameof(IsVisible));
    }

    private void SetOpenBySearch(bool open)
    {
        _settingBySearch = true;
        IsOpen = open;
        _settingBySearch = false;
    }
}
