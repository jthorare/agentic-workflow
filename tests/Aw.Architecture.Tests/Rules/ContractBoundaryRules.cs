using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Aw.Architecture.Tests.Rules;

/// <summary>
/// The wire contract's own rules (docs/csharp/sindri-contracts.md): Aw.Sindri.Contracts uses the BCL, Aw.Kernel and Vogen only, does no I/O, hides
/// secrets in ToString and reads answers with fields it doesn't know. And no project compiles another project's source: shared types live in a package.
/// </summary>
public static partial class ContractBoundaryRules
{
    /// <summary>The rule id.</summary>
    public const string Id = "ARCH-CONTRACT-001";

    private const string Sentinel = "s3ntinel-value";

    // The iPhone head builds only on a Mac, so a test can't reference it; its made-up screens are compiled into the phone's tests.
    private const string MacOnlyProject = "src/Sindri/Aw.Sindri.Ui.iOS.Host/";

    private static readonly string[] _assemblies = ["Aw.Kernel", "Vogen", "Vogen.SharedTypes"];
    private static readonly string[] _namespaces = ["System", "Vogen", "Aw.Kernel", "Microsoft.CodeAnalysis"];
    private static readonly string[] _refused = ["System.IO", "System.Net", "System.Console", "System.Diagnostics.Process", "Aw.Kernel.Data", "Aw.Kernel.Telemetry", "Aw.Kernel.Testing"];
    private static readonly string[] _plainData = ["System.Net.HttpStatusCode"];   // an enum under a refused namespace
    private static readonly string[] _notSecret = ["ErrorCode", "ExitCode", "ProjectKey", "SortKey", "CacheKey", "BaselineKey"];

    /// <summary>Checks what the contract's types use.</summary>
    /// <param name="edges">Dependency edges; only those that start under <paramref name="root"/> count.</param>
    /// <param name="root">The contract's root namespace.</param>
    /// <returns>One violation per refused use.</returns>
    public static IEnumerable<Violation> CheckUses(IEnumerable<Edge> edges, string root) =>
        edges
            .Where(e => Under(TypeNames.Qualified(e.Origin), root) && !Under(e.Target.FullName, root)
                && (!_namespaces.Any(n => Under(e.Target.FullName, n)) || (_refused.Any(n => Under(e.Target.FullName, n)) && !_plainData.Contains(e.Target.FullName, StringComparer.Ordinal))))
            .Select(e => new Violation(Id, $"{TypeNames.Qualified(e.Origin)} uses {e.Target.FullName}",
                "the contract holds records and constants only; move the code to the server or the client that needs it"));

    /// <summary>Checks the assemblies the contract refers to.</summary>
    /// <param name="references">Assembly names.</param>
    /// <returns>One violation per assembly that is not the BCL, Aw.Kernel or Vogen.</returns>
    public static IEnumerable<Violation> CheckReferences(IEnumerable<string> references) =>
        references
            .Where(r => !Under(r, "System") && !_assemblies.Contains(r, StringComparer.Ordinal))
            .Select(r => new Violation(Id, $"the contract references {r}", "keep the contract on the BCL, Aw.Kernel and Vogen"));

    /// <summary>Checks that a record with a secret hides it in ToString.</summary>
    /// <param name="types">The contract's types.</param>
    /// <returns>One violation per secret property of a record whose ToString is not "&lt;Name&gt;(hidden)".</returns>
    public static IEnumerable<Violation> CheckSecrets(IEnumerable<Type> types) =>
        from type in types
        where IsRecord(type) && !type.ContainsGenericParameters
        from property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
        where SecretName.IsMatch(property.Name) && !_notSecret.Contains(property.Name, StringComparer.Ordinal) && !Hides(type, property)
        select new Violation(Id, $"{type.FullName}.{property.Name} is not hidden by ToString",
            $"override ToString() to return \"{type.Name}(hidden)\", or add the name to the rule's list when it is no secret");

    /// <summary>Checks that nothing refuses a JSON field it doesn't know, so a newer server can add one.</summary>
    /// <param name="types">The contract's types.</param>
    /// <returns>One violation per type or context that refuses unknown fields.</returns>
    public static IEnumerable<Violation> CheckUnknownFields(IEnumerable<Type> types) =>
        types
            .Where(t => t.GetCustomAttribute<JsonUnmappedMemberHandlingAttribute>(inherit: false)?.UnmappedMemberHandling == JsonUnmappedMemberHandling.Disallow
                || t.GetCustomAttribute<JsonSourceGenerationOptionsAttribute>(inherit: false)?.UnmappedMemberHandling == JsonUnmappedMemberHandling.Disallow)
            .Select(t => new Violation(Id, $"{t.FullName} refuses JSON fields it doesn't know", "remove the Disallow setting: a newer server may add a field"));

    /// <summary>Checks that no project compiles source of another src/ project, and no src/ project compiles source from outside itself.</summary>
    /// <param name="projects">Each project's repo-relative path (with '/') and its XML.</param>
    /// <returns>One violation per such Compile item.</returns>
    public static IEnumerable<Violation> CheckCompileItems(IEnumerable<(string Path, string Xml)> projects) =>
        from project in projects
        let folder = project.Path[..(project.Path.LastIndexOf('/') + 1)]
        from item in XDocument.Parse(project.Xml).Descendants().Where(static e => e.Name.LocalName == "Compile")
        from include in ((string?)item.Attribute("Include") ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        let file = Resolved(folder, include)
        where !file.StartsWith(folder, StringComparison.Ordinal) && (InSrc(folder) || (InSrc(file) && !file.StartsWith(MacOnlyProject, StringComparison.Ordinal)))
        select new Violation(Id, $"{project.Path} compiles {file}", "reference the project that owns the type, or move the type to a package both may use");

    private static bool InSrc(string path) => path.StartsWith("src/", StringComparison.Ordinal);

    private static string Resolved(string folder, string include) =>
        Path.GetFullPath("/" + folder + include.Replace('\\', '/'))[1..];

    private static bool Under(string name, string root) => name == root || name.StartsWith(root + ".", StringComparison.Ordinal);

    // Each record, class or struct, has the compiler's PrintMembers.
    private static bool IsRecord(Type type) =>
        !type.IsAbstract && type.GetMethod("PrintMembers", BindingFlags.NonPublic | BindingFlags.Instance) is not null;

    // Only the exact hidden text passes: a ToString that can't be tried without values, or says anything more, counts as printing.
    private static bool Hides(Type type, PropertyInfo property)
    {
        var made = RuntimeHelpers.GetUninitializedObject(type);
        if (property.PropertyType == typeof(string) && property.CanWrite)
        {
            property.SetValue(made, Sentinel);
        }

        try
        {
            return made.ToString() == type.Name + "(hidden)";
        }
        catch (NullReferenceException)
        {
            return false;
        }
    }

    [GeneratedRegex("(Token|Secret|Key|Code|Password|Credential)s?(?![a-z])", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SecretName { get; }
}
