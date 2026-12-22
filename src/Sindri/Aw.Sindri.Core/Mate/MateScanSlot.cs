namespace Aw.Sindri.Core.Mate;

/// <summary>The lookups a scan of the ledger keeps (<see cref="IMateScanIndex"/>).</summary>
public enum MateScanSlot
{
    /// <summary>Run to the card it works for.</summary>
    Run,

    /// <summary>Launch to its run.</summary>
    Launch,

    /// <summary>A card's PR link: key 'target' newline 'card', value the card.</summary>
    Link,

    /// <summary>Card to its primary PR target.</summary>
    Primary,
}
