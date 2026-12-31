using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Json;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Kind on the HTTP API.</summary>
    [JsonConverter(typeof(StrictEnumConverter<Kind>))]
public enum Kind
{
        Ref,
        Str,
        Num,
        True,
        False,
        Null,
        And,
        Or,
        Not,
        Exists,
        LParen,
        RParen,
        Eq,
        Ne,
        Lt,
        Le,
        Gt,
        Ge,
        End,
}
