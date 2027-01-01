namespace Aw.Sindri.Core.PhonePush;

/// <summary>The alerts a paired phone wants. Silent refreshes are independent.</summary>
public sealed record PushCategories(bool NeedsYou = true, bool PrReady = true, bool MateUpdate = true)
{
    /// <summary>Both kinds of question share the same switch.</summary>
    public bool Allows(PushCategory category) => category switch
    {
        PushCategory.NeedsYou or PushCategory.NeedsYouHighRisk => NeedsYou,
        PushCategory.PrReady => PrReady,
        PushCategory.MateUpdate => MateUpdate,
        PushCategory.WidgetRefresh => true,
        _ => false,
    };
}
