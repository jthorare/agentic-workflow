namespace Aw.Sindri.Cli.Delegation;

/// <summary>Where a command line runs.</summary>
internal enum CliRoute
{
    /// <summary>Here, in the command line's own process.</summary>
    Here,

    /// <summary>The usage text: nothing is read.</summary>
    Help,

    /// <summary>'sindri-server &lt;args&gt;': the control plane itself, or its start.</summary>
    Daemon,

    /// <summary>'sindri-server --local &lt;args&gt;': a verb that works without a running control plane and needs the server's own code.</summary>
    Server,
}
