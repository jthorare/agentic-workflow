namespace Aw.Sindri.Contracts.Routes;

/// <summary>Names the command that sends a request record. It is data for the help generator; nothing reads it at run time.</summary>
/// <param name="verb">The words after 'sindri', such as "board card move".</param>
/// <param name="summary">One line of help.</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class SindriCliVerbAttribute(string verb, string summary) : Attribute
{
    /// <summary>The words after 'sindri'.</summary>
    public string Verb { get; } = verb;

    /// <summary>One line of help.</summary>
    public string Summary { get; } = summary;
}
