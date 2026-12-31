using System.Text.Json.Serialization;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>A card write's answer.</summary>
/// <param name="Accepted">The command id and the sequence of the last event the write recorded (the read-your-writes token); 0 when it recorded none.</param>
/// <param name="Card">The card as the views will hold it.</param>
/// <param name="Changed">Whether the write recorded an event; false for a delivery that found its work done.</param>
/// <param name="Warning">What the person should know although the write was made, or absent.</param>
public sealed record BoardCardResponse(CommandAccepted Accepted, BoardCardRow Card, bool Changed, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Warning = null);
