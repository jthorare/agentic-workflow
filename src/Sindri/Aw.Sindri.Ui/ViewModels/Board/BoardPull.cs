using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The two ways a pull request is written: a card holds 'owner/name#42', a review run its GitHub address.</summary>
internal static class BoardPull
{
    /// <summary>The repo and the number of 'owner/name#42'; null for any other text.</summary>
    internal static (string Repo, int Number)? Read(string reference) =>
        reference.Split('#') is [var repo, var digits]
        && repo.Split('/') is [{ Length: > 0 }, { Length: > 0 }]
        && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? (repo, number)
            : null;

    /// <summary>'owner/name#42' of 'https://github.com/owner/name/pull/42'; any other text as it is.</summary>
    internal static string OfAddress(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries) is [var owner, var name, "pull", var number, ..]
            ? $"{owner}/{name}#{number}"
            : address;
}
