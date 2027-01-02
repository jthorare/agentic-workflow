namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>What to start for a proof.</summary>
/// <param name="Program">The program.</param>
/// <param name="Arguments">Its arguments.</param>
/// <param name="Folder">Where it runs.</param>
/// <param name="Variables">What this one start tells it.</param>
internal sealed record ProofStart(string Program, IReadOnlyList<string> Arguments, string Folder, IReadOnlyDictionary<string, string> Variables)
{
    /// <summary>The program as it is started. A relative one is looked up in the checkout and not in this process's folder.</summary>
    /// <param name="named">The program as the owner named it.</param>
    /// <param name="tree">The checkout.</param>
    /// <returns>The program, or null when it is outside the checkout or not there.</returns>
    internal static string? Find(string named, string tree)
    {
        if (Path.IsPathRooted(named) || !named.Contains('/', StringComparison.Ordinal))
        {
            return named;
        }

        return InTree(tree, named);
    }

    /// <summary>A file of the checkout.</summary>
    /// <param name="tree">The checkout.</param>
    /// <param name="word">The file, from the root.</param>
    /// <returns>The file's full path, or null when it is outside the checkout or not there.</returns>
    internal static string? InTree(string tree, string word)
    {
        var found = CanonicalProofPath.Find(tree, Relative(word));
        return found.IsSuccess ? found.Value : null;
    }

    /// <summary>A path without a './' before it.</summary>
    /// <param name="named">The path.</param>
    /// <returns>The path from the root.</returns>
    internal static string Relative(string named) => named.StartsWith("./", StringComparison.Ordinal) ? named[2..] : named;
}
