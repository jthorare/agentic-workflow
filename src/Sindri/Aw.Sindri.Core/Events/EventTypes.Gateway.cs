namespace Aw.Sindri.Core.Events;

/// <summary>The gateway endpoint's event types.</summary>
public static partial class EventTypes
{
    /// <summary>The owner asked for a gateway token, and it was or was not minted (audit row, not public).</summary>
    public const string GatewayTokenMinted = "gateway.token.minted";
}
