namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Feature modules supply factories at module initialization. The shell owns order, names and placement.</summary>
internal sealed class PhoneTabRegistry
{
    internal static PhoneTabRegistry Shared { get; } = new();

    private readonly Dictionary<PhoneTabId, Func<PhoneTabKind>> _overrides = [];

    internal static void Override(PhoneTabId id, Func<PhoneTabKind> factory) => Shared.Register(id, factory);

    internal void Register(PhoneTabId id, Func<PhoneTabKind> factory) => _overrides.Add(id, factory);

    internal IReadOnlyList<PhoneTabKind> BuildAll(IEnumerable<PhoneTabKind> slots) =>
        [.. slots.Select(slot => _overrides.TryGetValue(slot.Id, out var factory) ? Replace(slot, factory()) : slot)];

    private static PhoneTabKind Replace(PhoneTabKind slot, PhoneTabKind feature) =>
        slot with { Make = feature.Make, View = feature.View, Beside = feature.Beside };
}
