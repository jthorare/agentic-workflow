using Aw.Sindri.Core.Commands;
using System.Text.Json;

namespace Aw.Sindri.Features.Boards;

/// <summary>Puts a shared board on a board with that repo's settings, or checks that it could.</summary>
/// <param name="Board">The board.</param>
/// <param name="Definition">The shared board's id.</param>
/// <param name="Settings">Each setting by its name.</param>
/// <param name="DryRun">Check and report, and write nothing.</param>
/// <param name="Adopt">Take over workflows that were set up by hand when their content fits.</param>
public sealed record ApplyBoardDefinitionRequest(string Board, string Definition, IReadOnlyDictionary<string, JsonElement> Settings, bool DryRun = false, bool Adopt = false) : ICommand<ApplyBoardDefinitionResponse>;
