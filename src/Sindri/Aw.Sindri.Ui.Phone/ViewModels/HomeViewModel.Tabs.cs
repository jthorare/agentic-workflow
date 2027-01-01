namespace Aw.Sindri.Ui.Phone.ViewModels;

internal sealed partial class HomeViewModel
{
    internal bool IsWide
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                OnChanged(nameof(Tabs));
                OnChanged(nameof(HasMore));
            }
        }
    }

    public bool HasMore => !IsWide && Pages.Any(static p => p.IsSecondary);

    public bool MoreSelected => Shown?.IsSecondary == true;

    public bool MoreBadge => Pages.Any(static p => p.IsSecondary && p.Model.Badge is { Length: > 0 });

    public string MoreName => "More, Wall and Usage" + (MoreSelected ? $", {Tab} selected" : string.Empty)
        + (MoreBadge ? ", new activity" : string.Empty);

    public string? NavigationNotice { get; internal set => Set(ref field, value); }

    public PhoneCommand ClearNotice => field ??= new(() => NavigationNotice = null);

    /// <summary>Gets a value indicating whether an answer is typed in Needs You and not sent. It is kept nowhere else.</summary>
    internal bool HoldsAnswer => Pages.Any(static p => p.Model is NeedsYouViewModel { HoldsText: true });

    /// <summary>Whether a tab is what the person sees.</summary>
    internal bool Shows(PhoneTabId tab) => Sheet is null && Shown?.Id == tab;

    /// <summary>Gets the tabs. Both lists hold the same objects, so only opening or closing the phone makes a button.</summary>
    public IReadOnlyList<TabItem> Tabs => IsWide ? AllTabs : ClosedTabs;

    private IReadOnlyList<TabItem> AllTabs => field ??= [.. Pages.Select(p => new TabItem(p.Label, p.Icon, new PhoneCommand(() => Open(p))))];

    private IReadOnlyList<TabItem> ClosedTabs => field ??= [.. AllTabs.Zip(Pages).Where(static t => !t.Second.IsSecondary).Select(static t => t.First)];

    internal IEnumerable<PhonePage> Secondary => Pages.Where(static p => p.IsSecondary);

    private void TabsChanged()
    {
        foreach (var (tab, page) in AllTabs.Zip(Pages))
        {
            tab.Show(page);
        }

        OnChanged(nameof(MoreName));
        OnChanged(nameof(MoreSelected));
        OnChanged(nameof(MoreBadge));
    }
}
