using System.Reflection;
using System.Text.Json.Serialization;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Commands;

namespace Aw.Sindri.Tests.Commands;

/// <summary>
/// The command line reads and sends the board and proof records of Aw.Sindri.Contracts, and the server has its own records of the same name. A field that only
/// the server's record has is lost without an error, so each one must be in both.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ContractFieldParityTests
{
    private static readonly string[] _areas = ["Aw.Sindri.Contracts.Boards.Http", "Aw.Sindri.Contracts.Home.Http"];

    private static readonly string[] _serverOnly =
    [
        "RegisterMcpRequest.Transport",   // why: 'sindri mcp register' calls its service in the process, never over HTTP
        "ArchiveBoardCardRequest.Variant", "ArchiveBoardCardRequest.CarriesProtectedFields",   // why: the server works them out to classify the command
    ];

    [Fact]
    public void Every_server_field_on_the_wire_is_in_the_contract_of_the_same_name()
    {
        var server = new[] { typeof(Core.Boards.BoardRow).Assembly, typeof(GetBoardOutcomesRequest).Assembly, typeof(BoardVerbs).Assembly }
            .SelectMany(static a => a.GetTypes())
            .Where(static t => !t.IsGenericTypeDefinition)
            .ToLookup(static t => t.Name, StringComparer.Ordinal);
        var pairs = typeof(SetBoardSettingsBody).Assembly.GetTypes()
            .Where(static t => _areas.Contains(t.Namespace, StringComparer.Ordinal))
            .SelectMany(t => server[t.Name].Select(s => (Contract: t, Server: s)))
            .ToList();

        var missing = pairs
            .SelectMany(static p => Fields(p.Server).Except(Fields(p.Contract), StringComparer.Ordinal).Select(f => p.Contract.Name + "." + f))
            .Except(_serverOnly, StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        Assert.Contains(pairs, static p => p.Contract == typeof(SetBoardSettingsBody));
        Assert.Empty(missing);
    }

    private static IEnumerable<string> Fields(Type type) => type.IsEnum
        ? Enum.GetNames(type)
        : type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(static p => p.GetCustomAttribute<JsonIgnoreAttribute>() is not { Condition: JsonIgnoreCondition.Always })
            .Select(static p => p.Name);
}
