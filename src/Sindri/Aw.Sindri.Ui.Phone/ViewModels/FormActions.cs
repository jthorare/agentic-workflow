using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the computer form's buttons do.</summary>
/// <param name="Submit">The main button, with the computer the fields name.</param>
/// <param name="UseKey">The main button with SSH key chosen.</param>
/// <param name="Remove">Remove computer.</param>
/// <param name="Cancel">Cancel.</param>
internal sealed record FormActions(Func<Computer, Task> Submit, Func<Computer, Task> UseKey, Action Remove, Action Cancel);
