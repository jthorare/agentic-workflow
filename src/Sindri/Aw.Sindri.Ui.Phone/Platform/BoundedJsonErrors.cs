using Aw.Kernel;

namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Error definitions mapped by <see cref="BoundedJsonCodec.Deserialize{T}"/>.</summary>
/// <param name="Empty">Returned when the UTF-8 payload is empty.</param>
/// <param name="TooLarge">Returned when the UTF-8 payload exceeds the byte cap.</param>
/// <param name="Invalid">Returned when JSON decoding fails.</param>
internal readonly record struct BoundedJsonErrors(ErrorDefinition Empty, ErrorDefinition TooLarge, ErrorDefinition Invalid);
