using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.LibraryRoots;

/// <summary>Turns the 'aw' root off ('context.sources.library.stateDir: off') or back on. On removes only an 'off': a folder the owner named stays. Only the owner.</summary>
/// <param name="callers">The caller.</param>
/// <param name="writer">Plans the edit.</param>
/// <param name="live">The profile as it is now.</param>
/// <param name="write">Checks and saves it.</param>
internal sealed class SetLibraryAwService(ICallerContextAccessor callers, IProfileKeyWriter writer, IProfileSource live, LibraryProfileWrite write) : IService<SetLibraryAwRequest, LibraryRootResponse>
{
    private const string Key = "context.sources.library.stateDir";

    public async ValueTask<Result<LibraryRootResponse>> Handle(SetLibraryAwRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "turning the aw folder on or off") is { } refusal)
        {
            return refusal;
        }

        if (!request.On)
        {
            return write.Save(writer.PlanText(Key, "off"));
        }

        var loaded = await live.Load(cancellationToken).ConfigureAwait(false);
        return loaded.IsError ? loaded.Error
            : IsOff(loaded.Value.Profile.Context) ? write.Save(writer.PlanRemove(Key))
            : new LibraryRootResponse(Changed: false);
    }

    private static bool IsOff(JsonElement? context) =>
        context is { ValueKind: JsonValueKind.Object } section
        && section.TryGetProperty("sources", out var sources) && sources.ValueKind == JsonValueKind.Object
        && sources.TryGetProperty("library", out var library) && library.ValueKind == JsonValueKind.Object
        && library.TryGetProperty("stateDir", out var stateDir) && stateDir.ValueKind == JsonValueKind.String
        && string.Equals(stateDir.GetString(), "off", StringComparison.Ordinal);
}
