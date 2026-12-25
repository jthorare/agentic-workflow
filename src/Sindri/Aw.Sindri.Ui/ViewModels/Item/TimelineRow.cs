namespace Aw.Sindri.Ui.ViewModels.Item;

/// <summary>One timeline entry as the sheet shows it (UI spec §4.6, #3136): time, product-words heading, and the API's one scrubbed line.</summary>
/// <param name="Sequence">The ledger sequence.</param>
/// <param name="Time">The local time ("11:55:00").</param>
/// <param name="Type">The served event type.</param>
/// <param name="Actor">The served actor.</param>
/// <param name="Line">The line as served (plain text).</param>
internal sealed record TimelineRow(long Sequence, string Time, string Type, string Actor, string Line)
{
    /// <summary>The entry in product words ("Created by you").</summary>
    public string Heading => Labels.TimelineHeading(Type, Actor);

    /// <summary>The entry's accessible name: time, heading and line.</summary>
    public string Name => Time + " " + Heading + ": " + Line;
}
