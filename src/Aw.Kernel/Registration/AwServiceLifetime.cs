namespace Aw.Kernel.Registration;

/// <summary>How long the container reuses a service instance.</summary>
public enum AwServiceLifetime
{
    /// <summary>Once per container.</summary>
    Singleton,
    /// <summary>Once per scope.</summary>
    Scoped,
    /// <summary>Once per resolution.</summary>
    Transient,
}
