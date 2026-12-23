namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One tab of a connected computer. The list of them is Views/PhoneTabs.cs; a tab goes in only when it is finished.</summary>
/// <param name="Label">The word on the tab bar, also the tab's title.</param>
/// <param name="Make">Makes the view model for one computer.</param>
/// <param name="View">Makes the view. It gets the view model as its data context.</param>
internal sealed record PhoneTabKind(string Label, Func<PhoneTabContext, IPhoneTab> Make, Func<object> View);
