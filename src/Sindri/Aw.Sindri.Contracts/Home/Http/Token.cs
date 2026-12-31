using System.Text.Json.Nodes;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>One token: its kind, the source text, the 1-based column and the value of a literal.</summary>
public readonly record struct Token(Kind Kind, string Text, int Column, JsonNode? Value = null);
