using System.Reflection;
using Aw.Kernel.Json;
using Aw.Sindri.Cli;
using Aw.Sindri.Cli.Commands;
using Aw.Sindri.Client;

namespace Aw.Sindri.Tests.Commands;

/// <summary>
/// The command line is NativeAOT, so a type that CliJson lacks fails only when a person runs the verb that needs it. This reads every generic call the two assemblies compile to and asks CliJson for each JSON type.
/// </summary>
public sealed class CliJsonTests
{
    private const int MethodSpecTable = 0x2B000000;

    [Fact, Trait("Lane", "unit")]
    public void Every_type_a_verb_reads_or_writes_is_in_the_command_lines_json()
    {
        var options = CliJson.CreateOptions();

        var used = new[] { typeof(CommandTable).Assembly, typeof(ControlPlaneClient).Assembly }.SelectMany(static a => JsonTypes(a.ManifestModule)).Distinct().ToList();

        Assert.True(used.Count > 100, $"only {used.Count} JSON types were found, so the scan is broken");
        var missing = used.Where(t => !options.TryGetTypeInfo(t, out _)).Select(static t => t.FullName).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "add to CliJsonContext: " + string.Join(", ", missing));
    }

    private static IEnumerable<Type> JsonTypes(Module module)
    {
        for (var row = 1; ; row++)
        {
            MethodBase? method;
            try
            {
                method = module.ResolveMethod(MethodSpecTable | row);
            }
            catch (ArgumentOutOfRangeException)
            {
                yield break;   // past the table's last row
            }
            catch (ArgumentException)
            {
                continue;   // names a type parameter of its caller: the caller's own callers name the real type
            }

            if (method is MethodInfo { IsGenericMethod: true } call && (call.DeclaringType == typeof(ControlPlaneClient) || call.DeclaringType == typeof(Output) || call.DeclaringType == typeof(AwJson)))
            {
                foreach (var type in call.GetGenericArguments().Where(static t => !t.ContainsGenericParameters))
                {
                    yield return type;
                }
            }
        }
    }
}
