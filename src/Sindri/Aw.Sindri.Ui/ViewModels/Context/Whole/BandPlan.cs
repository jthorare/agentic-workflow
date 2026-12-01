namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>Which kinds <see cref="AreaCanvasLayout"/> puts in its left, middle and right bands.</summary>
internal enum BandPlan
{
    /// <summary>An opened area: Entry points | Core (Requests, Services, Responses) | Data and effects.</summary>
    Area,

    /// <summary>An opened concept (#4830): Why | Product | Code.</summary>
    Concept,
}
