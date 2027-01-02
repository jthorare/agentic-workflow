namespace Aw.Kernel.Registration;

/// <summary>Registers a Sindri command behind the command gate.</summary>
/// <param name="validator">The request validator, or null to accept all requests.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AwCommandAttribute(Type? validator = null) : Attribute
{
    /// <summary>The request validator, or null to accept all requests.</summary>
    public Type? Validator { get; } = validator;
}
