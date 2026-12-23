namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One agent that is out of usage, in Sindri's own words.</summary>
/// <param name="Title">Who stopped, at which limit, and when it resets.</param>
/// <param name="From">The agent or lane it is about.</param>
internal sealed record UsageStop(string Title, string From);
