namespace Aw.Kernel.Registration;

/// <summary>Registers a Sindri query behind validation.</summary>
/// <param name="validator">The request validator, or null to accept all requests.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AwQueryAttribute(Type? validator = null) : Attribute
{
    /// <summary>The request validator, or null to accept all requests.</summary>
    public Type? Validator { get; } = validator;
}
