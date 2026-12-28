using System.Text.Json.Serialization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Events;

/// <summary>'launch.revived' (issue 6385): a person brought a launch that ended as lost back to live.</summary>
/// <param name="Launch">The launch.</param>
/// <param name="Item">Its item.</param>
public sealed record LaunchRevived([property: JsonPropertyName("launchId")] LaunchId Launch, ItemId Item);
