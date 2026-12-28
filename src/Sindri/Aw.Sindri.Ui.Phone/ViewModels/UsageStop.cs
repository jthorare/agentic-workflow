namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One agent that is out of usage.</summary>
/// <param name="Title">Who stopped; for a lane in Sindri's own words, with the limit and when it resets.</param>
internal sealed record UsageStop(string Title)
{
    /// <summary>Gets since when it stands and what is left of its provider, or null where the title says it all.</summary>
    public string? Detail { get; init; }
}
