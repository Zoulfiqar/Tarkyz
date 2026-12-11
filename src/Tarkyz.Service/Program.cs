using Tarkyz.Service;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);

// Lets the executable also run as a proper Windows Service when installed with
// `sc create` / New-Service, while still behaving like a normal console app during
// development (`dotnet run`).
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "TarkyzService";
});

builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
