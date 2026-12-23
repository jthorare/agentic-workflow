namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One agent that is out of usage, in Sindri's own words.</summary>
/// <param name="Title">Who stopped, at which limit, and when it resets.</param>
internal sealed record UsageStop(string Title);
