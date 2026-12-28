using System.Text.Json.Serialization;

namespace Aw.Judge.Core.Questions;

/// <summary>
/// How many files the pack filters dropped, by reason: counts only, because a file name is itself information. The secret
/// count is "sensitive" in JSON: a redactor replaces the value of a field named "secret", and the count no longer reads back.
/// </summary>
/// <param name="Secret">Files with a secret file name or a secret in their text.</param>
/// <param name="Denied">Files a denyPaths glob matched.</param>
public sealed record ModelPickWithheld([property: JsonPropertyName("sensitive")] int Secret, int Denied);
