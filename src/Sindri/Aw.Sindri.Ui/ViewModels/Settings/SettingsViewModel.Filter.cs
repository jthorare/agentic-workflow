namespace Aw.Sindri.Ui.ViewModels.Settings;

/// <summary>The Settings filter box (#3362): what is typed and which sections show.</summary>
internal sealed partial class SettingsViewModel
{
    /// <summary>What the filter box holds; empty shows the chosen section (#3362).</summary>
    public string Filter
    {
        get;
        set
        {
            if (string.Equals(field, value, StringComparison.Ordinal))
            {
                return;
            }

            field = value;
            OnChanged(nameof(Filter));
            NotifyShown();
        }
    } = string.Empty;

    /// <summary>True when the page has the setup checklist and the filter keeps it.</summary>
    public bool ShowsSetup => Shows(SettingsSection.Setup);

    /// <summary>True when the page has the model-choice line and it shows.</summary>
    public bool ShowsModelChoice => HasModelChoice && Shows(SettingsSection.Choices);

    /// <summary>True when the page has the label-choice line and it shows.</summary>
    public bool ShowsLabelChoice => HasLabelChoice && Shows(SettingsSection.Choices);

    /// <summary>True when the page has the product-surface-choice line and it shows.</summary>
    public bool ShowsSurfaceChoice => HasSurfaceChoice && Shows(SettingsSection.Choices);

    /// <summary>True when the page has the standing instructions and the filter keeps them.</summary>
    public bool ShowsInstructions => Shows(SettingsSection.Instructions);

    /// <summary>True when the page has the Sandbox section and the filter keeps it.</summary>
    public bool ShowsSandbox => Shows(SettingsSection.Sandbox);

    /// <summary>True when the page has the Library card and the filter keeps it.</summary>
    public bool ShowsLibrary => Shows(SettingsSection.Library);

    /// <summary>True when the page has a Connections card and the filter keeps the group.</summary>
    public bool ShowsConnections => Shows(SettingsSection.Connections);

    /// <summary>True when Sindri serves remote access and the filter keeps the card.</summary>
    public bool ShowsRemoteAccess => Shows(SettingsSection.RemoteAccess);

    /// <summary>The filter box's placeholder.</summary>
    public string FilterPlaceholder { get; } = Labels.SettingsFilterPlaceholder;

    /// <summary>The line under the no-match line: how to clear the filter.</summary>
    public string NoMatchHint { get; } = Labels.SettingsNoMatchHint;

    /// <summary>The line shown when no section matches the filter.</summary>
    public string NoMatchText => Labels.SettingsNoMatch(Filter.Trim());

    /// <summary>True when the "This app" section (Reduce motion, Text size) stays under the filter.</summary>
    public bool ShowsThisApp => Shows(SettingsSection.ThisApp);

    /// <summary>True when a filter is typed and no section on this page matches it.</summary>
    public bool HasNoMatch => Searching && Listed().Count == 0;

    // A section is shown when this page has it, the filter keeps it and, without a filter, it is the chosen one.
    private bool Shows(SettingsSection section) => Has(section) && (_gathering || (Matches(section) && (Searching || section == Section)));

    private bool Matches(SettingsSection section) => SettingsFilter.Matches(section, Filter, _shown[(int)section]);

    private bool HasChoices => HasModelChoice || HasLabelChoice || HasSurfaceChoice;

    private bool Has(SettingsSection section) => section switch
    {
        SettingsSection.Setup => HasSetup,
        SettingsSection.Choices => HasChoices,
        SettingsSection.Instructions => StandingInstructions is not null,
        SettingsSection.Sandbox => HasSandbox,
        SettingsSection.Library => HasLibrary,
        SettingsSection.Connections => HasConnections,
        SettingsSection.RemoteAccess => RemoteAccess is { IsAvailable: true },
        SettingsSection.ThisApp => true,
        _ => false,
    };

    // What each section shows now, read from the page by the view so the filter matches the words a person sees (#3362).
    private readonly string[] _shown = [.. Enumerable.Repeat(string.Empty, Enum.GetValues<SettingsSection>().Length)];

    /// <summary>Records the text a section shows; the filter matches it besides the section's synonyms.</summary>
    /// <param name="section">The section.</param>
    /// <param name="text">Its headings, row labels, buttons and descriptions.</param>
    internal void SetShownText(SettingsSection section, string text) => _shown[(int)section] = text;

    private void NotifyShown()
    {
        NotifyVisibility();
        OnChanged(nameof(HasNoMatch));
        OnChanged(nameof(NoMatchText));
        OnChanged(nameof(SectionList));
        OnChanged(nameof(SelectedEntry));
        OnChanged(nameof(FoundInText));
        OnChanged(nameof(HasFoundIn));
    }

    private void NotifyVisibility()
    {
        OnChanged(nameof(ShowsSetup));
        OnChanged(nameof(ShowsModelChoice));
        OnChanged(nameof(ShowsLabelChoice));
        OnChanged(nameof(ShowsSurfaceChoice));
        OnChanged(nameof(ShowsInstructions));
        OnChanged(nameof(ShowsSandbox));
        OnChanged(nameof(ShowsLibrary));
        OnChanged(nameof(ShowsConnections));
        OnChanged(nameof(ShowsRemoteAccess));
        OnChanged(nameof(ShowsThisApp));
    }
}
