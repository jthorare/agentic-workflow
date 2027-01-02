namespace Aw.Sindri.Client;

/// <summary>What the verb tables of 'sindri' and 'sindri-server' share.</summary>
internal static class VerbArguments
{
    /// <summary>The flag 'sindri' puts before a verb that it hands over: 'sindri-server' runs that one verb in process and ends.</summary>
    internal const string LocalFlag = "--local";

    /// <summary>Reads arguments that may hold only '--json'.</summary>
    /// <param name="rest">The arguments after the verb.</param>
    /// <returns>Whether it was there, or null when there is anything else.</returns>
    internal static bool? Json(string[] rest) => rest switch
    {
        [] => false,
        ["--json"] => true,
        _ => null,
    };
}
