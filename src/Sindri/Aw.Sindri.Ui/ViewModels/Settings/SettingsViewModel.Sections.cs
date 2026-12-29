namespace Aw.Sindri.Ui.ViewModels.Settings;

/// <summary>
/// Settings' list of sections: one section shows at a time. While a filter is typed, every section it keeps shows and the
/// list holds only those, so each found setting's section is named.
/// </summary>
internal sealed partial class SettingsViewModel
{
    private static readonly SettingsSection[] _pageOrder = Enum.GetValues<SettingsSection>();
    private SettingsSectionEntry[] _listed = [];
    private SettingsSection? _picked;
    private bool _gathering;

    /// <summary>The list's accessible name.</summary>
    public string SectionListName { get; } = Labels.SettingsSectionList;

    /// <summary>The sections the list holds. The same instance while its rows do not change, so the list keeps its focus.</summary>
    public IReadOnlyList<SettingsSectionEntry> SectionList
    {
        get
        {
            var now = Listed().Select(static s => new SettingsSectionEntry(s, Labels.SettingsSectionName(s))).ToArray();
            if (!now.SequenceEqual(_listed))
            {
                _listed = now;
            }

            return _listed;
        }
    }

    /// <summary>The row the list has selected; choosing another shows its section.</summary>
    public SettingsSectionEntry? SelectedEntry
    {
        get => SectionList.FirstOrDefault(e => e.Section == Section);
        set
        {
            if (value is null || value.Section == Section)
            {
                return;   // a list that was given new rows writes null back
            }

            _picked = value.Section;
            NotifyShown();
        }
    }

    /// <summary>The line naming the sections a filter found; empty without a filter or a match.</summary>
    public string FoundInText => Searching && !HasNoMatch ? Labels.SettingsFoundIn(string.Join(", ", SectionList.Select(static e => e.Name))) : string.Empty;

    /// <summary>True when <see cref="FoundInText"/> has words.</summary>
    public bool HasFoundIn => FoundInText.Length > 0;

    /// <summary>True when a filter is typed.</summary>
    internal bool Searching => Filter.Trim().Length > 0;

    // The chosen section; the first listed one while the chosen one is not listed (filtered out, or not answered yet).
    private SettingsSection Section
    {
        get
        {
            var listed = Listed();
            var wanted = _picked ?? (ThisAppFirst ? SettingsSection.ThisApp : SettingsSection.Setup);
            return listed.Count == 0 || listed.Contains(wanted) ? wanted : listed[0];
        }
    }

    /// <summary>Shows a section: a way in that names it, or Enter on a found one. Clears the filter.</summary>
    /// <param name="section">The section.</param>
    internal void Open(SettingsSection section)
    {
        _picked = section;
        Filter = string.Empty;
        NotifyShown();
    }

    /// <summary>Holds the section a person is working in, so setup finishing does not move the page from under them.</summary>
    internal void Keep()
    {
        if (!Searching)
        {
            _picked ??= Section;
        }
    }

    /// <summary>
    /// Shows every section while <paramref name="read"/> reads their words: a section that was never shown has no
    /// controls to read yet.
    /// </summary>
    /// <param name="read">Lays the page out and reads it.</param>
    internal void Gather(Action read)
    {
        _gathering = true;
        try
        {
            NotifyVisibility();
            read();
        }
        finally
        {
            _gathering = false;
        }
    }

    // In the order the list and the page draw them: "This app" first once setup is done.
    private List<SettingsSection> Listed()
    {
        var order = ThisAppFirst ? _pageOrder.Where(static s => s != SettingsSection.ThisApp).Prepend(SettingsSection.ThisApp) : _pageOrder;
        return [.. order.Where(s => Has(s) && Matches(s))];
    }
}
