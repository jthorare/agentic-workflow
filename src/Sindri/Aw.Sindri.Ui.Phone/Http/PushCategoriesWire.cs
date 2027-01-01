namespace Aw.Sindri.Ui.Phone.Http;

/// <summary>Which alerts the computer may send to this phone.</summary>
internal sealed record PushCategoriesWire(bool NeedsYou, bool PrReady, bool MateUpdate);
