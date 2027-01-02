using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>What a proposal changes (issue 3787). A proposal is a typed record; nothing edits the repo directly.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProposalKind>))]
public enum ProposalKind
{
    /// <summary>An edit to one skill's files under skills/&lt;name&gt;/.</summary>
    SkillEdit,

    /// <summary>A style rule: a rule record under rules/engineering/ plus its check.</summary>
    StyleRule,

    /// <summary>A change to docs/.</summary>
    Docs,

    /// <summary>Any other repo change; always needs approval.</summary>
    Code,
}
