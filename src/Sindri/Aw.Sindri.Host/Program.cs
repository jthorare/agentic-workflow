using Aw.Sindri.Host.Commands;

return await LocalCommandTable.Run(args, Environment.GetEnvironmentVariable, TimeProvider.System).ConfigureAwait(false);
