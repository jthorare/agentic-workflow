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
                TabsChanged();
            }
        }
    }

    public bool HasMore => !IsWide && Pages.Any(static p => p.IsSecondary);

    public bool MoreSelected => Shown?.IsSecondary == true;

    public bool MoreBadge => Pages.Any(static p => p.IsSecondary && p.Model.Badge is { Length: > 0 });

    public string MoreName => "More, Wall and Usage" + (MoreSelected ? $", {Tab} selected" : string.Empty)
        + (MoreBadge ? ", new activity" : string.Empty);

    public string? NavigationNotice { get; internal set => Set(ref field, value); }

    public PhoneCommand ClearNotice => new(() => NavigationNotice = null);

    /// <summary>Gets a value indicating whether an answer is typed in Needs You and not sent. It is kept nowhere else.</summary>
    internal bool HoldsAnswer => Pages.Any(static p => p.Model is NeedsYouViewModel { HoldsText: true });

    /// <summary>Whether a tab is what the person sees.</summary>
    internal bool Shows(PhoneTabId tab) => Sheet is null && Shown?.Id == tab;

    public IReadOnlyList<TabItem> Tabs => [.. Pages.Where(p => IsWide || !p.IsSecondary).Select(Item)];

    internal IEnumerable<PhonePage> Secondary => Pages.Where(static p => p.IsSecondary);

    private TabItem Item(PhonePage page) => new(page.Label, page.IsShown, new PhoneCommand(() => Open(page)), page.Model.Badge, page.Icon);

    private void TabsChanged()
    {
        OnChanged(nameof(Tabs));
        OnChanged(nameof(HasMore));
        OnChanged(nameof(MoreName));
        OnChanged(nameof(MoreSelected));
        OnChanged(nameof(MoreBadge));
    }
}
