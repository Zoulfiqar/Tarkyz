using Tarkyz.Watchdog;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "TarkyzWatchdog";
});

builder.Services.AddHostedService<WatchdogWorker>();

var host = builder.Build();
host.Run();
