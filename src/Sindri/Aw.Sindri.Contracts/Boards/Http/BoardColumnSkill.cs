namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>One skill in a column's list: the installed name of the skill and which of the card's values it gets.</summary>
/// <param name="Skill">The installed name, <c language="text">name</c> or <c language="text">plugin:name</c>.</param>
/// <param name="Input">The value of the card the skill gets.</param>
public sealed record BoardColumnSkill(string Skill, ColumnSkillInput Input = ColumnSkillInput.None)
{
    public string? Output { get; init; }
    public string? Args { get; init; }
}
