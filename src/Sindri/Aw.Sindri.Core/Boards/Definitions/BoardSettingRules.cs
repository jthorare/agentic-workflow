using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Core.Boards.Definitions;

/// <summary>The rules of the settings of a board file.</summary>
internal static partial class BoardSettingRules
{
    private const string None = "none";

    public static string? Wrong(IReadOnlyDictionary<string, BoardSetting>? settings)
    {
        if (settings is null)
        {
            return null;
        }

        if (settings.Count > BoardDefinition.MaxEntries)
        {
            return "more than 200 settings";
        }

        var position = 0;
        foreach (var (name, setting) in settings)
        {
            position++;
            if (Setting(name, setting) is { } wrong)
            {
                return string.Create(CultureInfo.InvariantCulture, $"setting {position}: {wrong}");
            }
        }

        return null;
    }

    private static string? Setting(string name, BoardSetting setting)
    {
        if (name.Length > DefaultBoard.MaxName || !NamePattern.IsMatch(name))
        {
            return "its name starts with a lower-case letter and holds letters, digits, '.' and '-', at most 80";
        }

        if (!BoardSettingType.All.Contains(setting.Type, StringComparer.Ordinal))
        {
            return "its type is one of " + string.Join(", ", BoardSettingType.All);
        }

        if (!Options(setting))
        {
            return "'options' is 1 to 200 different lower-case words, given exactly for the type 'choice'";
        }

        return Fits(setting) ? null : "its default doesn't fit its type; a type that holds a name takes only 'none', and 'logins' also []";
    }

    private static bool Options(BoardSetting setting) =>
        string.Equals(setting.Type, BoardSettingType.Choice, StringComparison.Ordinal)
            ? setting.Options is { Count: > 0 and <= BoardDefinition.MaxEntries } options
                && options.All(BoardDefinitionRules.IsSlug)
                && new HashSet<string>(options, StringComparer.Ordinal).Count == options.Count
            : setting.Options is null;

    private static bool Fits(BoardSetting setting)
    {
        if (setting.Default is not { } value)
        {
            return true;
        }

        var text = value is JsonValue scalar && scalar.TryGetValue<string>(out var read) ? read : null;
        return setting.Type switch
        {
            BoardSettingType.Number => value.GetValueKind() == JsonValueKind.Number,
            BoardSettingType.Agent => text is not null && BoardDefinitionRules.IsSlug(text),
            BoardSettingType.Choice => text is not null && setting.Options!.Contains(text, StringComparer.Ordinal),   // why: Options() refused a choice without them
            BoardSettingType.Logins when value is JsonArray list => list.Count == 0,
            _ => string.Equals(text, None, StringComparison.Ordinal),
        };
    }

    [GeneratedRegex(@"\A[a-z][a-zA-Z0-9.-]*\z", RegexOptions.None, 1000)]
    private static partial Regex NamePattern { get; }
}
