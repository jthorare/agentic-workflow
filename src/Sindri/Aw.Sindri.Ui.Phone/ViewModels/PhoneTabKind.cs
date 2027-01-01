namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One tab of a connected computer. The list of them is Views/PhoneTabs.cs.</summary>
/// <param name="Label">The word on the tab bar, also the tab's title.</param>
/// <param name="Make">Makes the view model for one computer.</param>
/// <param name="View">Makes the view. It gets the view model as its data context.</param>
/// <param name="Icon">The tab bar's drawing, one of <see cref="PhoneIcons"/>; a plain square when none is named.</param>
internal sealed record PhoneTabKind(string Label, Func<PhoneTabContext, IPhoneTab> Make, Func<object> View, string Icon = PhoneIcons.Other)
{
    internal PhoneTabId Id { get; init; }

    internal bool IsSecondary => Id is PhoneTabId.Wall or PhoneTabId.Usage;

    internal PhonePage Page(PhoneTabContext context, IPhoneTab? sample = null) =>
        new(Label, sample ?? Make(context), View) { Id = Id, Icon = Icon, Beside = Beside };

    /// <summary>Gets what makes the view that stands in the computer's row while the tab shows, or null.</summary>
    public Func<object>? Beside { get; init; }
}
