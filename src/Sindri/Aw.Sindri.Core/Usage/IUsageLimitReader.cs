namespace Aw.Sindri.Core.Usage;

/// <summary>Reads how much of one provider is left from what the provider wrote on this computer. It calls nobody.</summary>
public interface IUsageLimitReader
{
    /// <summary>Reads the newest figure.</summary>
    /// <returns>The provider's figure, or why there is none.</returns>
    public ProviderUsageLimit Read();
}
