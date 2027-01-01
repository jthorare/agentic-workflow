namespace Aw.Kernel.Registration;

/// <summary>Registers a concrete service. Repeat with different interfaces to forward to the same registration.</summary>
/// <param name="lifetime">The lifetime shared by all registrations of this type.</param>
/// <param name="serviceType">The interface to forward, or null for just the concrete type.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class AwServiceAttribute(AwServiceLifetime lifetime, Type? serviceType = null) : Attribute
{
    /// <summary>Gets the service lifetime.</summary>
    public AwServiceLifetime Lifetime { get; } = lifetime;

    /// <summary>The interface to forward, or null for just the concrete type.</summary>
    public Type? ServiceType { get; } = serviceType;
}
