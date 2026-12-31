using Microsoft.CodeAnalysis;

namespace Aw.Generators;

/// <summary>Generates explicit registrations from Aw.Kernel attributes.</summary>
[Generator]
#pragma warning disable CA1515 // Roslyn instantiates generators through their public parameterless constructor.
public sealed class DiRegistrationGenerator : IIncrementalGenerator
#pragma warning restore CA1515
{
    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
    }
}
