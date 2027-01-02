using Aw.Sindri.Cli.Commands;

return await CommandTable.Run(args, Environment.GetEnvironmentVariable, TimeProvider.System).ConfigureAwait(false);
