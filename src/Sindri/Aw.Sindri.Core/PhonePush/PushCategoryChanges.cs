namespace Aw.Sindri.Core.PhonePush;

/// <summary>Each omitted field keeps its value, including when a phone renews its token.</summary>
public sealed record PushCategoryChanges(bool? NeedsYou = null, bool? PrReady = null, bool? MateUpdate = null);
