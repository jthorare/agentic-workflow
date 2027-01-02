using System.Globalization;
using Aw.Evidence.Core.Lint;

namespace Aw.Evidence.Core.Ios;

/// <summary>The rules of a frame that shows more than a screen at rest: one with the keyboard up, and one taken after the phone was folded with the app running.</summary>
internal static class PhoneStates
{
    private const string Page = "Slot";   // the part of PhoneView that keeps clear of the safe area and the keyboard
    private const double LeftByKeyboard = 0.75;   // the keyboard takes about 40% of either screen, so a page taller than this has none
    private const double Slack = 0.5;

    internal static IEnumerable<LintFinding> Check(PhoneNode root, IosScreen screen)
    {
        List<PhoneNode> shown = [.. Visible(root)];
        return [.. screen.Keyboard is { } box ? Keyboard(shown, root, box) : [], .. screen.Fold is { } fold ? Kept(shown, fold) : []];
    }

    private static IEnumerable<LintFinding> Keyboard(List<PhoneNode> shown, PhoneNode root, string name)
    {
        var page = shown.Find(static n => string.Equals(n.Name, Page, StringComparison.Ordinal));
        if (page is null || page.Y + page.Height > root.Height * LeftByKeyboard)
        {
            yield return new(LintRule.Keyboard, name, "the keyboard isn't up");
        }
        else if (Box(shown, name) is not { } box)
        {
            yield return new(LintRule.Keyboard, name, "this text box doesn't show");
        }
        else if (box.Y < page.Y - Slack || box.Y + box.Height > page.Y + page.Height + Slack)
        {
            yield return new(LintRule.Keyboard, name, string.Create(
                CultureInfo.InvariantCulture, $"the box is at {box.Y:0.#} to {box.Y + box.Height:0.#}, and the keyboard leaves {page.Y:0.#} to {page.Y + page.Height:0.#}"));
        }
    }

    private static IEnumerable<LintFinding> Kept(List<PhoneNode> shown, IosFold fold)
    {
        var typed = Box(shown, fold.Box)?.Text;
        if (!string.Equals(typed, fold.Draft, StringComparison.Ordinal))
        {
            yield return new(LintRule.LostOnFold, fold.Box, typed is null ? "the box with the draft doesn't show" : $"the draft is \"{typed}\" and was \"{fold.Draft}\"");
        }

        foreach (var text in (fold.Keeps ?? []).Where(t => !shown.Exists(n => Says(n, t))))
        {
            yield return new(LintRule.LostOnFold, text, "doesn't show any more");
        }
    }

    private static PhoneNode? Box(List<PhoneNode> shown, string name) =>
        shown.Find(n => n.Type.EndsWith("TextBox", StringComparison.Ordinal) && string.Equals(n.Name, name, StringComparison.Ordinal));

    private static bool Says(PhoneNode node, string text) =>
        string.Equals(node.Text, text, StringComparison.Ordinal) || string.Equals(node.Name, text, StringComparison.Ordinal);

    private static IEnumerable<PhoneNode> Visible(PhoneNode node) => node.Visible ? node.Children.SelectMany(Visible).Prepend(node) : [];
}
