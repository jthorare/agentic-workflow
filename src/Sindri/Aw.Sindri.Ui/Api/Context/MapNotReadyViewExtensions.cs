using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Contracts.Context;

namespace Aw.Sindri.Ui.Api.Context;

/// <summary>Client-side interpretation of MapNotReadyView.</summary>
internal static class MapNotReadyViewExtensions
{
    extension(MapNotReadyView)
    {
        /// <summary>The refusal with neither member (an older API, or a lens refusal).</summary>
        internal static MapNotReadyView None => new(Building: null, NoMap: null);

        /// <summary>Reads the two members off a refusal's extensions; a member that does not read is absent.</summary>
        /// <param name="error">The refusal.</param>
        /// <param name="options">The app's JSON options (SindriApiClient.Json).</param>
        /// <returns>What it carried.</returns>
        internal static MapNotReadyView From(Error error, System.Text.Json.JsonSerializerOptions options)
        {
            ArgumentNullException.ThrowIfNull(error);
            return new MapNotReadyView(Member<MapBuildingView>(error, "building", options), Member<MapNotBuiltView>(error, "noMap", options));
        }
    }

    private static T? Member<T>(Error error, string name, System.Text.Json.JsonSerializerOptions options)
        where T : class
    {
        var member = error.Extensions?.FirstOrDefault(e => string.Equals(e.Key, name, StringComparison.Ordinal));
        if (member is not { Value.ValueKind: System.Text.Json.JsonValueKind.Object } found)
        {
            return null;
        }

        var read = AwJson.Deserialize<T>(System.Text.Encoding.UTF8.GetBytes(found.Value.GetRawText()), options);
        return read.IsSuccess ? read.Value : null;
    }
}
