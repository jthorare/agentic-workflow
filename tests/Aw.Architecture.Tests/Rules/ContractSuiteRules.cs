namespace Aw.Architecture.Tests.Rules;

/// <summary>
/// ARCH-PORT-003: a Core port that an Infrastructure class implements has a contract class in tests, so its fake and its
/// adapter answer the same. The list holds the ports that had none when the rule came; it only gets shorter.
/// </summary>
internal static class ContractSuiteRules
{
    public const string Id = "ARCH-PORT-003";

    public static IReadOnlyList<string> AdapterPorts(IEnumerable<Type> types) =>
        throw new NotSupportedException();

    public static IReadOnlyList<Violation> Check(IReadOnlyCollection<string> ports, IEnumerable<string> testSources, IReadOnlyCollection<string> allowed) =>
        throw new NotSupportedException();
}
