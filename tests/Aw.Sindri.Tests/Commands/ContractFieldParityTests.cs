using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards.Http;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Commands;

namespace Aw.Sindri.Tests.Commands;

/// <summary>
/// The command line reads and sends the Http records of Aw.Sindri.Contracts, and the server has its own records of the same name. A field that only the
/// server's record has is lost without an error, so each one must be in both.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ContractFieldParityTests
{
    private static readonly JsonSerializerOptions _json = SindriJson.CreateOptions();

    private static readonly string[] _serverOnly =
    [
        "ArchiveBoardCardRequest.variant", "ArchiveBoardCardRequest.carriesProtectedFields",   // why: the server works them out to classify the command
        "RepoStatus.name", "RepoStatus.path",   // why: the profile's record of this name is another type; the contract mirrors the code index's
        "SandboxBlockerLine.quiet",   // why: the contract works it out from the state
    ];

    [Fact]
    public void Every_server_field_on_the_wire_is_in_the_contract_of_the_same_name()
    {
        var server = new[] { typeof(Core.CardContracts.BoardRow).Assembly, typeof(GetBoardOutcomesRequest).Assembly, typeof(BoardVerbs).Assembly }
            .SelectMany(static a => a.GetTypes())
            .ToLookup(static t => t.Name, StringComparer.Ordinal);
        var pairs = typeof(SetBoardSettingsBody).Assembly.GetTypes()
            .Where(static t => t.Namespace?.EndsWith(".Http", StringComparison.Ordinal) == true)
            .SelectMany(t => server[t.Name].Select(s => (Contract: t, Server: s)))
            .Where(static p => Fields(p.Contract).Count > 0 && Fields(p.Server).Count > 0)
            .ToList();

        var missing = pairs
            .SelectMany(static p => Fields(p.Server).Except(Fields(p.Contract), StringComparer.Ordinal).Select(f => p.Contract.Name + "." + f))
            .Except(_serverOnly, StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Contains(pairs, static p => p.Contract == typeof(SetBoardSettingsBody));
        Assert.True(missing.Count == 0, "add to the contract: " + string.Join(", ", missing));
    }

    // the names the host's JSON contexts write or read; empty for a type that never goes over HTTP
    private static IReadOnlyList<string> Fields(Type type) =>
        !type.ContainsGenericParameters && !type.IsByRefLike && _json.TryGetTypeInfo(type, out var info) && info.Kind == JsonTypeInfoKind.Object
            ? [.. info.Properties.Where(static p => p.Get is not null || p.Set is not null).Select(static p => p.Name)]
            : [];
}
