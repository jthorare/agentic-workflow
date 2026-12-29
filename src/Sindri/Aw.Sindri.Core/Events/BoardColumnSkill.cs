using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Events;

/// <summary>One skill in a column's list: the installed name of the skill and which of the card's values it gets.</summary>
/// <param name="Skill">The installed name, <c language="text">name</c> or <c language="text">plugin:name</c>.</param>
/// <param name="Input">The value of the card the skill gets.</param>
public sealed record BoardColumnSkill(string Skill, ColumnSkillInput Input = ColumnSkillInput.None)
{
    /// <summary>The output to take, when <see cref="Input"/> is <see cref="ColumnSkillInput.Path"/>. None, or 'spec', is the card's spec.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Output { get; init; }

    /// <summary>Fixed arguments typed after the value, one space between two, such as <c language="text">--ready --skip-initial-review</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Args { get; init; }
}
