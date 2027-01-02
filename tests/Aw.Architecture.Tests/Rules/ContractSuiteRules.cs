using System.Text.RegularExpressions;

namespace Aw.Architecture.Tests.Rules;

/// <summary>
/// ARCH-PORT-003: a Core port that an Infrastructure class implements has a contract class in tests, so its fake and its
/// adapter answer the same. The list holds the ports that had none when the rule came; it only gets shorter.
/// </summary>
internal static partial class ContractSuiteRules
{
    public const string Id = "ARCH-PORT-003";

    private const string AddFix = "write a <Port>Contract class under tests/ and run it against the fake and every adapter "
        + "(.agents/rules/csharp-testing.md, Fakes, not mocks)";

    private const string RemoveFix = "remove its line from tests/Aw.Architecture.Tests/PortsWithoutContract.txt";

    /// <summary>The Core interfaces that a class in an Infrastructure namespace implements.</summary>
    /// <param name="types">The types of the production assemblies.</param>
    /// <returns>Their full names, sorted.</returns>
    public static IReadOnlyList<string> AdapterPorts(IEnumerable<Type> types) =>
        [.. types.Where(static t => t.IsClass && In(t, "Infrastructure"))
            .SelectMany(static t => t.GetInterfaces())
            .Where(static i => In(i, "Core"))
            .Select(NameOf)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    /// <summary>Checks the ports against the contract classes and the list.</summary>
    /// <param name="ports">Full names of the ports with an adapter.</param>
    /// <param name="testSources">The text of the test files that may hold a contract class.</param>
    /// <param name="allowed">Full names of the ports that may still lack one.</param>
    /// <returns>One violation per new port without a contract class and per line of the list that isn't needed.</returns>
    public static IReadOnlyList<Violation> Check(IReadOnlyCollection<string> ports, IEnumerable<string> testSources, IReadOnlyCollection<string> allowed)
    {
        // why: a contract that works through a fixture names its port only in its doc comment, so comments count for the name
        var named = testSources.Where(static s => ContractClass.IsMatch(Comment.Replace(s, string.Empty)))
            .SelectMany(static s => InterfaceName.Matches(s).Select(static m => m.Value))
            .ToHashSet(StringComparer.Ordinal);
        var missing = ports.Where(p => !named.Contains(p[(p.LastIndexOf('.') + 1)..])).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. missing.Except(allowed, StringComparer.Ordinal)
                .Select(static p => new Violation(Id, $"{p} has an adapter and no contract class", AddFix)),
            .. allowed.Where(p => !missing.Contains(p))
                .Select(static p => new Violation(Id, $"{p} is listed, but it has a contract class or is no port with an adapter any more", RemoveFix)),
        ];
    }

    private static bool In(Type type, string layer) => type.Namespace?.Split('.').Contains(layer, StringComparer.Ordinal) == true;

    private static string NameOf(Type port) => $"{port.Namespace}.{port.Name.Split('`')[0]}";

    [GeneratedRegex("//[^\n]*", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Comment { get; }

    // why: a sealed ...ContractTests class runs the contract of one port and may hold doubles of others, so it is no contract itself
    [GeneratedRegex(@"\bclass \w*Contract\b|\babstract (partial )?class \w*Contract", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ContractClass { get; }

    [GeneratedRegex(@"\bI[A-Z]\w*", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex InterfaceName { get; }
}
