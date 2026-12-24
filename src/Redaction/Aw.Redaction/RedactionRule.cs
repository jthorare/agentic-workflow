using System.Text.RegularExpressions;

namespace Aw.Redaction;

/// <summary>One pattern. When the pattern has a group named v, only that group is redacted (the value of a
/// KEY=value pair, the token after Bearer); otherwise the whole match is.</summary>
/// <param name="Id">The rule id the placeholder names.</param>
/// <param name="Pattern">The regex: explicit ASCII classes, no \b, \s or \d (spec §4c).</param>
/// <param name="Options">Extra options; <see cref="RegexOptions.CultureInvariant"/> and
/// <see cref="RegexOptions.ExplicitCapture"/> are always added.</param>
/// <param name="Gate">What every match must contain, so a text without it skips the regex; null (a configured
/// pattern) always runs. Not part of the rules digest: a sound gate never changes what the rule matches.</param>
/// <param name="FixedPrefix">True when every match starts with one of a few fixed literals (sk-ant-, ghp_, AKIA,
/// -----BEGIN) followed by a long token, so byte noise doesn't match by chance: these are the rules
/// <see cref="Redactor.FixedPrefixRules"/> runs on a binary file's lines. A rule that matches on shape alone (a URL
/// with a password, a name=value pair) is false. Not part of the rules digest: it changes no match.</param>
internal sealed record RedactionRule(string Id, string Pattern, RegexOptions Options = RegexOptions.None, RuleGate? Gate = null, bool FixedPrefix = false);
