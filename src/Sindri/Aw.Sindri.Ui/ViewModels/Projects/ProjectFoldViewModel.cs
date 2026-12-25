using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>A fold under the rows ("Finished", "Hidden"): closed until opened, and kept open across reads.</summary>
internal sealed class ProjectFoldViewModel : ObservableObject
{
    private bool? _openBeforeSearch;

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
    public bool IsOpen { get; set => Set(ref field, value); }

    /// <summary>The cards, as the server orders them.</summary>
    public ObservableCollection<ProjectCardViewModel> Cards { get; } = [];

    /// <summary>Opens or closes the fold.</summary>
    internal void Toggle() => IsOpen = !IsOpen;

    /// <summary>Opens the fold while search matches a row in it, and restores its prior state once search clears (#2965).</summary>
    /// <param name="searching">True while a search query is active.</param>
    internal void SetSearchOpen(bool searching)
    {
        if (searching)
        {
            _openBeforeSearch ??= IsOpen;
            if (Count > 0)
            {
                IsOpen = true;
            }
        }
        else if (_openBeforeSearch is { } was)
        {
            _openBeforeSearch = null;
            IsOpen = was;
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
}
