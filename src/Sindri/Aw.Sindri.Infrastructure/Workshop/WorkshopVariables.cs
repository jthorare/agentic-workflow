namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Which variables a settings file may set. The settings of shells, language runtimes, build tools and git aren't the app's own; those belong into the step's words, where the person sees them.</summary>
internal static class WorkshopVariables
{
    // harmless ones that a prefix below would refuse
    private static readonly HashSet<string> _harmless = new(StringComparer.OrdinalIgnoreCase)
    {
        "PYTHONUNBUFFERED", "PYTHONDONTWRITEBYTECODE", "PYTHONIOENCODING", "PYTHONUTF8", "PYTHONHASHSEED",
        "DOTNET_ENVIRONMENT", "DOTNET_CLI_TELEMETRY_OPTOUT", "DOTNET_NOLOGO", "DOTNET_USE_POLLING_FILE_WATCHER", "DOTNET_RUNNING_IN_CONTAINER",
    };

    private static readonly HashSet<string> _refused = new(StringComparer.OrdinalIgnoreCase)
    {
        WorkshopEnvironment.Mark, "PATH", "HOME", "SHELL", "ENV", "BASH_ENV", "SHELLOPTS", "BASHOPTS", "PROMPT_COMMAND", "PS4", "IFS", "CDPATH", "ZDOTDIR",
        "NODE_OPTIONS", "NODE_PATH", "NODE_REPL_EXTERNAL_MODULE", "BUN_OPTIONS", "BUN_INSPECT_PRELOAD",
        "RUBYOPT", "RUBYLIB", "GEM_HOME", "GEM_PATH", "PHPRC", "PHP_INI_SCAN_DIR", "TCLLIBPATH",
        "_JAVA_OPTIONS", "JDK_JAVA_OPTIONS", "CLASSPATH", "M2_HOME", "ASPNETCORE_HOSTINGSTARTUPASSEMBLIES",
        "SSH_ASKPASS", "EDITOR", "VISUAL", "PAGER", "MANPAGER", "BROWSER", "LESSOPEN", "LESSCLOSE",
        "GCONV_PATH", "LOCPATH", "GLIBC_TUNABLES", "OPENSSL_CONF", "OPENSSL_ENGINES", "OPENSSL_MODULES",
        "MAKEFLAGS", "MAKEFILES", "GNUMAKEFLAGS", "CC", "CXX", "RUSTFLAGS", "DOCKER_CONFIG", "AWS_CONFIG_FILE", "KUBECONFIG", "COMPOSER_HOME", "PSMODULEPATH",
        "GOFLAGS", "GOROOT", "GOPATH", "GOBIN", "GOTOOLCHAIN", "GOENV", "GOPROXY",
        "XDG_CONFIG_HOME", "XDG_CONFIG_DIRS", "XDG_DATA_HOME", "XDG_DATA_DIRS",
    };

    private static readonly string[] _prefixes =
    [
        "LD_", "DYLD_", "PERL", "PYTHON", "PIP_", "UV_", "CONDA_", "NPM_CONFIG_", "PNPM_", "YARN_", "COREPACK_", "BUNDLE_", "BUNDLER_", "LUA_", "JAVA_", "MAVEN_", "GRADLE_",
        "DOTNET_", "CORECLR_", "COR_", "COMPLUS_", "MSBUILD", "NUGET_", "GIT_", "CARGO_", "RUSTC", "RUSTUP_", "ERL_", "ELIXIR_",
    ];

    /// <summary>Whether a settings file may set a variable.</summary>
    /// <param name="name">The variable, in any case: npm reads its own in small letters too.</param>
    /// <returns>True when it may.</returns>
    internal static bool MaySet(string name) =>
        _harmless.Contains(name) || (!_refused.Contains(name) && !_prefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase)));
}
