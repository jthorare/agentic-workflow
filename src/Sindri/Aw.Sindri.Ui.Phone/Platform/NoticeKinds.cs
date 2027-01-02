namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Which alerts the person wants. One choice for all computers.</summary>
/// <param name="NeedsYou">A question waits.</param>
/// <param name="PrReady">A pull request is ready for review.</param>
/// <param name="MateUpdate">A card asked the Mate.</param>
public sealed record NoticeKinds(bool NeedsYou = true, bool PrReady = true, bool MateUpdate = true)
{
    /// <summary>Gets every kind, which a new phone starts with.</summary>
    public static NoticeKinds All { get; } = new();
}
