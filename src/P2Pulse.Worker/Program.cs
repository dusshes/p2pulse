using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using P2Pulse.Collectors;
using P2Pulse.Core.Models;
using P2Pulse.Infrastructure;
using P2Pulse.Worker;
using P2Pulse.Worker.Options;
using P2Pulse.Worker.Payments;
using P2Pulse.Worker.Scheduling;

var runOnce = args.Any(static argument =>
    string.Equals(argument, "--once", StringComparison.OrdinalIgnoreCase));
var hostArguments = args
    .Where(static argument => !string.Equals(argument, "--once", StringComparison.OrdinalIgnoreCase))
    .ToArray();

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = hostArguments,
    // appsettings.json копируется в каталог сборки, поэтому конфигурация не зависит
    // от рабочей директории, заданной профилем запуска или пользователем.
    ContentRootPath = AppContext.BaseDirectory,
});

// Корневая конфигурация состоит из секций Exchanges, Targets и Output.
// Ошибки в ней обнаруживаются до первого сетевого запроса.
builder.Services
    .AddOptions<P2PulseOptions>()
    .Bind(builder.Configuration)
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<P2PulseOptions>, P2PulseOptionsValidator>();

// P2PulsePoller разрешает коллектор по имени биржи, поэтому новый коллектор
// не требует изменений в Program.cs или Worker.
var options = builder.Configuration.Get<P2PulseOptions>() ?? new P2PulseOptions();
var postgresConnectionString = builder.Configuration.GetConnectionString("Postgres");
builder.Services.AddP2PulseInfrastructure(options, postgresConnectionString);
builder.Services.AddP2PCollectors();
builder.Services.AddSingleton<IPollingJitter, RandomPollingJitter>();
builder.Services.AddSingleton<P2PulsePoller>();

if (options.Output.EnablePostgres)
{
    builder.Services.AddHostedService<PostgresInitializationService>();
    builder.Services.AddHostedService<PaymentMethodSyncService>();
}

if (runOnce)
{
    builder.Services.AddHostedService<RunOnceHostedService>();
}
else
{
    builder.Services.AddHostedService<P2PulseWorker>();
}

var host = builder.Build();
await host.RunAsync();
