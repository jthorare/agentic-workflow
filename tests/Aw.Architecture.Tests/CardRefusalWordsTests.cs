using System.Reflection;

namespace Aw.Architecture.Tests;

/// <summary>
/// A pressed Start and a column's skill refuse in the same words (issues 6086 and 6782). The app and Sindri share no layer for one text, so
/// each has its own, and this is the project that sees both.
/// </summary>
[Trait("Lane", "unit")]
public sealed class CardRefusalWordsTests
{
    [Theory]
    [InlineData("QueueFull", "SND-WAKE-006")]
    [InlineData("UncertainEarlier", "SND-WAKE-008")]
    [InlineData("AgentUnavailable", "SND-WAKE-009")]
    [InlineData("OutOfUsage", "SND-WAKE-010")]
    [InlineData("TriesUsed", "SND-WAKE-011")]
    [InlineData("ChooseRepository", "SND-WAKE-017")]
    [InlineData("SkillValueMissing", "SND-WAKE-019")]
    [InlineData("NotEntered", "SND-WAKE-020")]
    public void Sindri_says_what_the_app_says(string name, string code)
    {
        var words = Type("Aw.Sindri.Features", "Aw.Sindri.Features.Boards.CardRefusalWords")
            .GetField(name, BindingFlags.NonPublic | BindingFlags.Static)!; // why: a missing field fails the test here
        var app = Type("Aw.Sindri.Ui", "Aw.Sindri.Ui.ViewModels.Labels")
            .GetMethod("CardWakeRefused", BindingFlags.NonPublic | BindingFlags.Static)!; // why: a missing method fails the test here

        Assert.Equal((string?)words.GetRawConstantValue(), (string?)app.Invoke(null, [code]), StringComparer.Ordinal);
    }

    private static Type Type(string assembly, string name) => Assembly.Load(assembly).GetType(name, throwOnError: true)!; // why: throwOnError
}
