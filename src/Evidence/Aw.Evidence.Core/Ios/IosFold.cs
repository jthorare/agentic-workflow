using System.Text.Json.Serialization;

namespace Aw.Evidence.Core.Ios;

/// <summary>
/// A screen that is folded while it shows: it opens on the closed phone, somebody types a draft, and the phone is opened and closed again with the app running.
/// Both frames are taken after such a fold, and each must still hold the draft and the texts.
/// </summary>
/// <param name="Box">The automation name of the text box.</param>
/// <param name="Draft">What is typed in it.</param>
/// <param name="Keeps">Texts or names that must show too, such as the title of the chosen item.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IosFold(string Box, string Draft, IReadOnlyList<string>? Keeps = null);
