using System.Text.RegularExpressions;
using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Where a notification leads. Everything in it came over the network, so <see cref="Read"/> is the only way to make one.</summary>
internal sealed partial record PhoneNote
{
    /// <summary>The longest reply that is kept in the phone's own notice.</summary>
    internal const int ReplyMax = 2000;

    private PhoneNote(InstallId install, string category)
    {
        (Install, Category) = (install, category);
    }

    /// <summary>Gets the computer's install id.</summary>
    internal InstallId Install { get; }

    /// <summary>Gets one of <see cref="NoticeCategories"/>.</summary>
    internal string Category { get; }

    /// <summary>Gets the card of the question, or the id of the question to the Mate.</summary>
    internal string? Target { get; private init; }

    /// <summary>Gets the pull request's repo.</summary>
    internal string? Repo { get; private init; }

    /// <summary>Gets the pull request's number.</summary>
    internal int? Pull { get; private init; }

    /// <summary>Gets when the notification arrived. A question asked later is another question.</summary>
    internal DateTimeOffset At { get; private init; }

    /// <summary>Gets a reply that didn't go through. Only the phone's own notice carries one.</summary>
    internal string? Reply { get; init; }

    /// <summary>Checks what a notification carries.</summary>
    /// <param name="field">Reads one field as text, or null.</param>
    /// <param name="at">When it arrived.</param>
    /// <param name="own">True for a notice this phone made; only that one may carry a reply.</param>
    /// <returns>Where it leads, or null when any field is wrong.</returns>
    internal static PhoneNote? Read(Func<string, string?> field, DateTimeOffset at, bool own)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (InstallId.Create(field("open")) is not { IsSuccess: true } install || field("category") is not { } category)
        {
            return null;
        }

        var note = new PhoneNote(install.Value, category) { At = at, Reply = own && field("reply") is { Length: > 0 and <= ReplyMax } reply ? reply : null };
        var target = field("target");
        return category switch
        {
            NoticeCategories.NeedsYou or NoticeCategories.HighRisk => target is null || Card.IsMatch(target) ? note with { Target = target } : null,
            NoticeCategories.MateUpdate => target is null || Guid.TryParseExact(target, "D", out _) ? note with { Target = target } : null,
            NoticeCategories.PrReady => Pulled(note, field("repo"), field("pr")),
            _ => null,
        };
    }

    /// <summary>Gets the fields of the phone's own notice, which <see cref="Read"/> takes back.</summary>
    /// <returns>Names and values.</returns>
    internal IReadOnlyDictionary<string, string> Fields()
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal) { ["open"] = Install.Value, ["category"] = Category };
        if (Target is not null)
        {
            fields["target"] = Target;
        }

        if (Reply is not null)
        {
            fields["reply"] = Reply;
        }

        return fields;
    }

    /// <summary>The reply stays out of the text.</summary>
    /// <returns>The category.</returns>
    public override string ToString() => $"{nameof(PhoneNote)} {Category}";

    private static PhoneNote? Pulled(PhoneNote note, string? repo, string? pull) =>
        repo is not null && Slug.IsMatch(repo)
            && int.TryParse(pull, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) && number > 0
            ? note with { Repo = repo, Pull = number }
            : null;

    // Neither part may be dots only: '../x' would leave the path it is put in.
    [GeneratedRegex(@"^(?!\.+/)[A-Za-z0-9_.-]{1,100}/(?!\.+\z)[A-Za-z0-9_.-]{1,100}\z", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Slug { get; }

    // BoardCardId's own shape
    [GeneratedRegex(@"^(?!.*\.\.)[A-Za-z0-9][A-Za-z0-9._:-]{0,127}\z", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Card { get; }
}
