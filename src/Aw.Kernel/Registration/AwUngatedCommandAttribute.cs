namespace Aw.Kernel.Registration;

/// <summary>Registers a Sindri command that takes its own gate around writes.</summary>
/// <param name="validator">The request validator, or null to accept all requests.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AwUngatedCommandAttribute(Type? validator = null) : Attribute
{
    /// <summary>The request validator, or null to accept all requests.</summary>
    public Type? Validator { get; } = validator;
}
